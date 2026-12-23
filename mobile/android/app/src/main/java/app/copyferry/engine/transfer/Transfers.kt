package app.copyferry.engine.transfer

import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Environment
import android.os.StatFs
import android.provider.MediaStore
import android.provider.OpenableColumns
import android.webkit.MimeTypeMap
import app.copyferry.engine.Settings
import app.copyferry.engine.net.Envelope
import app.copyferry.engine.net.MessageTypes
import app.copyferry.engine.net.PcConnection
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.launch
import okhttp3.Call
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.Request
import okhttp3.RequestBody
import okhttp3.RequestBody.Companion.toRequestBody
import okio.BufferedSink
import org.json.JSONArray
import org.json.JSONObject
import java.io.IOException
import java.io.InputStream
import java.security.MessageDigest
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicLong

/** One transfer as the UI shows it (M-05 Recent, M-08). */
class TransferItem(
  val id: String,
  val pcId: String,
  val incoming: Boolean,
  val name: String,
  val fileCount: Int,
  val total: Long,
) {
  val done = AtomicLong()
  @Volatile var state = "waiting" // waiting | transferring | done | failed | cancelled
    set(v) {
      val now = System.currentTimeMillis()
      if (v == "transferring" && startedAt == 0L) startedAt = now
      // Once done, speed is the average for the whole transfer, so finished rows can show it.
      if (v == "done" && startedAt > 0) speed = total * 1000.0 / maxOf(1L, now - startedAt)
      field = v
    }
  @Volatile private var startedAt = 0L
  @Volatile var error: String? = null
  /** Accept files: Ask every time. The PC's offer waits for Accept or Reject. */
  @Volatile var asking = false
  /** Received: what Open shows (the single file). */
  @Volatile var savedUri: Uri? = null
  @Volatile var savedMime: String? = null
  /** For history: the sent files, or the received files once verified. */
  @Volatile var uris: List<Uri> = emptyList()
  internal var recorded = false
  val createdAt = stamp()
  val active get() = state == "waiting" || state == "transferring"

  // Speed for "24 MB/s · 8 s left", smoothed over the publish ticks.
  @Volatile var speed = 0.0
  private var lastBytes = 0L
  private var lastAt = createdAt
  fun sampleSpeed(now: Long) {
    if (state != "transferring" || now - lastAt < 500) return
    val instant = (done.get() - lastBytes) * 1000.0 / (now - lastAt)
    speed = if (speed == 0.0) instant else speed * 0.7 + instant * 0.3
    lastBytes = done.get(); lastAt = now
  }

  internal var job: Job? = null
  @Volatile internal var call: Call? = null

  private companion object {
    val last = AtomicLong()
    /** Rows made in the same millisecond (one pick of many files) still sort in the order they were picked. */
    fun stamp() = last.updateAndGet { maxOf(it + 1, System.currentTimeMillis()) }
  }
}

/** Picked or shared content, ready to offer. */
private class Source(val uri: Uri, val name: String, val size: Long, val mime: String)

/**
 * Files both ways (SPEC sections 8 and 9, docs/PROTOCOL.md). Streams with 256 KB buffers, hashes while it goes,
 * and lets the PC compare SHA-256 before anything counts as done. Received files go to Download/CopyFerry
 * through MediaStore, so no storage permission is needed (SPEC section 11).
 */
class Transfers(
  private val context: Context,
  private val scope: CoroutineScope,
  private val connection: (String) -> PcConnection?,
  private val changed: () -> Unit,
  private val received: (TransferItem) -> Unit,
  private val asked: (TransferItem) -> Unit,
) {
  companion object {
    const val BUFFER = 256 * 1024
    private const val SPACE_MARGIN = 64L * 1024 * 1024
    private val JSON = "application/json".toMediaType()
    private val BYTES = "application/octet-stream".toMediaType()
    /** No answer to Ask in this time counts as Reject, like on the PC. */
    private const val ASK_MS = 60_000L
    /** The PC may hold our offer up to 60 s while its user decides (PROTOCOL.md, REJECTED). */
    private const val OFFER_WAIT_S = 75L
  }

  private val pending = ConcurrentHashMap<String, List<JSONObject>>()

  private val items = ConcurrentHashMap<String, TransferItem>()
  // Sends wait here, in order, until fewer than Files at once (Settings) are moving.
  private val queue = ArrayDeque<Pair<TransferItem, suspend () -> Unit>>()
  private var running = 0

  fun all(): List<TransferItem> = items.values.sortedByDescending { it.createdAt }.take(50)
  fun anyActive() = items.values.any { it.active }

  /** Transfers that ended since the last call, each returned once (history records them). */
  @Synchronized fun takeFinished(): List<TransferItem> =
    items.values.filter { !it.active && !it.recorded }.onEach { it.recorded = true }

  // ---- Phone to PC ----

  /** Offers and uploads [uris] (picker, share sheet), one transfer per file, queued. Returns how many files were taken. */
  fun send(pcId: String, uris: List<Uri>): Int {
    val sources = uris.mapNotNull { describe(it) }
    for (s in sources) {
      val item = TransferItem(UUID.randomUUID().toString(), pcId, false, s.name, 1, s.size)
      item.uris = listOf(s.uri)
      items[item.id] = item
      synchronized(this) { queue.addLast(item to { upload(item, listOf(s)) }) }
    }
    if (sources.isNotEmpty()) { pump(); changed() }
    return sources.size
  }

  /** Starts queued sends while fewer than Files at once are moving. Also called when that setting changes. */
  @Synchronized fun pump() {
    while (running < Settings.parallel && queue.isNotEmpty()) {
      val (item, work) = queue.removeFirst()
      if (!item.active) continue // cancelled while waiting
      running++
      val job = scope.launch { work() }
      item.job = job
      job.invokeOnCompletion { synchronized(this) { running-- }; pump() }
    }
  }

  private suspend fun upload(item: TransferItem, sources: List<Source>) {
    val c = connection(item.pcId) ?: return fail(item, "CONNECTION_LOST")
    try {
      val files = JSONArray()
      sources.forEachIndexed { i, s ->
        files.put(JSONObject().put("fileId", "f${i + 1}").put("relativePath", s.name).put("size", s.size).put("mime", s.mime))
      }
      post(c, "/v1/transfers", JSONObject().put("transferId", item.id).put("files", files), waitSeconds = OFFER_WAIT_S)
      item.state = "transferring"; changed()

      val hashes = JSONArray()
      sources.forEachIndexed { i, s ->
        currentCoroutineContext().ensureActive()
        val digest = MessageDigest.getInstance("SHA-256")
        val body = object : RequestBody() {
          override fun contentType() = BYTES
          override fun contentLength() = s.size
          override fun isOneShot() = true
          override fun writeTo(sink: BufferedSink) {
            val input = context.contentResolver.openInputStream(s.uri) ?: throw SourceGone()
            input.use { copy(it, s.size, digest, item) { buf, n -> sink.write(buf, 0, n) } }
          }
        }
        val req = (c.request("/v1/transfers/${item.id}/files/f${i + 1}") ?: throw Lost()).put(body).build()
        execute(c, item, req).close()
        hashes.put(JSONObject().put("fileId", "f${i + 1}").put("sha256", hex(digest.digest())))
      }
      post(c, "/v1/transfers/${item.id}/complete", JSONObject().put("files", hashes))
      item.state = "done"; changed()
    } catch (e: Throwable) {
      end(item, e)
    }
  }

  // ---- PC to phone ----

  /** <c>transfer.offer</c>: accept at once (Always) or ask first (Ask every time), then download each file in order. */
  fun onOffer(pcId: String, data: JSONObject) {
    val id = data.optString("transferId")
    val arr = data.optJSONArray("files") ?: return
    if (id.isEmpty() || items.containsKey(id) || arr.length() == 0) return
    val files = (0 until arr.length()).map { arr.getJSONObject(it) }
    val total = files.sumOf { it.optLong("size") }
    val first = files[0].optString("relativePath").substringAfterLast('/')
    val name = if (files.size == 1) first else files[0].optString("relativePath").substringBefore('/')
    val item = TransferItem(id, pcId, true, name, files.size, total)
    items[id] = item
    if (Settings.askFiles) {
      item.asking = true
      pending[id] = files
      changed()
      asked(item)
      scope.launch { delay(ASK_MS); answer(id, false) }
      return
    }
    changed()
    start(item, files)
  }

  /** The user's answer to Ask. Reject tells the PC with code REJECTED. */
  fun answer(id: String, accept: Boolean) {
    val item = items[id]?.takeIf { it.asking } ?: return
    item.asking = false
    val files = pending.remove(id) ?: return
    if (accept) { changed(); start(item, files); return }
    item.state = "cancelled"
    reject(item, "REJECTED")
    changed()
  }

  private fun start(item: TransferItem, files: List<JSONObject>) {
    if (StatFs(Environment.getExternalStorageDirectory().path).availableBytes < item.total + SPACE_MARGIN) {
      item.state = "failed"; item.error = "DISK_FULL"; changed()
      reject(item, "DISK_FULL")
      return
    }
    item.job = scope.launch { download(item, files) } // the PC limits how many it offers at once
  }

  private fun reject(item: TransferItem, code: String) {
    connection(item.pcId)?.send(Envelope.create(MessageTypes.TRANSFER_REJECT, JSONObject().put("transferId", item.id).put("code", code)))
  }

  private suspend fun download(item: TransferItem, files: List<JSONObject>) {
    val c = connection(item.pcId) ?: return fail(item, "CONNECTION_LOST")
    val resolver = context.contentResolver
    val saved = mutableListOf<Uri>()
    try {
      item.state = "transferring"; changed()
      val hashes = JSONArray()
      for (f in files) {
        currentCoroutineContext().ensureActive()
        val fileId = f.getString("fileId")
        val size = f.optLong("size")
        val (dir, name) = FileNames.split(f.optString("relativePath"))
        val mime = f.optString("mime").ifBlank { null } ?: mimeOf(name)
        val values = ContentValues().apply {
          put(MediaStore.Downloads.DISPLAY_NAME, name)
          put(MediaStore.Downloads.MIME_TYPE, mime)
          put(MediaStore.Downloads.RELATIVE_PATH, "${Environment.DIRECTORY_DOWNLOADS}/CopyFerry$dir")
          put(MediaStore.Downloads.IS_PENDING, 1) // hidden from other apps until verified
        }
        val uri = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values) ?: throw Unwritable()
        saved += uri
        val digest = MessageDigest.getInstance("SHA-256")
        val req = (c.request("/v1/transfers/${item.id}/files/$fileId") ?: throw Lost()).get().build()
        execute(c, item, req).use { res ->
          val out = resolver.openOutputStream(uri) ?: throw Unwritable()
          out.use { o -> copy(res.body!!.byteStream(), size, digest, item) { buf, n -> o.write(buf, 0, n) } }
        }
        hashes.put(JSONObject().put("fileId", fileId).put("sha256", hex(digest.digest())))
        if (files.size == 1) { item.savedUri = uri; item.savedMime = mime }
      }
      post(c, "/v1/transfers/${item.id}/complete", JSONObject().put("files", hashes))
      val visible = ContentValues().apply { put(MediaStore.Downloads.IS_PENDING, 0) }
      saved.forEach { resolver.update(it, visible, null, null) }
      item.uris = saved.toList()
      item.state = "done"; changed()
      received(item)
    } catch (e: Throwable) {
      saved.forEach { runCatching { resolver.delete(it, null, null) } } // nothing half-written stays (UC-12)
      end(item, e)
    }
  }

  // ---- Both ----

  /** The user tapped Cancel (UC-12): stop, clean up, tell the PC. */
  fun cancel(id: String) {
    val item = items[id]?.takeIf { it.active } ?: return
    if (item.asking) return answer(id, false)
    item.state = "cancelled"
    item.call?.cancel()
    item.job?.cancel()
    connection(item.pcId)?.send(Envelope.create(MessageTypes.TRANSFER_CANCEL, JSONObject().put("transferId", id)))
    changed()
  }

  /** The PC sent <c>transfer.cancel</c> or <c>transfer.failed</c>. */
  fun onRemoteEnd(type: String, data: JSONObject) {
    val item = items[data.optString("transferId")]?.takeIf { it.active } ?: return
    if (type == MessageTypes.TRANSFER_CANCEL) item.state = "cancelled"
    else { item.state = "failed"; item.error = data.optString("code").ifBlank { "FAILED" } }
    item.call?.cancel()
    item.job?.cancel()
    changed()
  }

  /** The PC went away: nothing in flight can finish (resume arrives in M6). */
  fun onOffline(pcId: String) {
    items.values.filter { it.pcId == pcId && it.active }.forEach {
      it.asking = false; pending.remove(it.id)
      it.state = "failed"; it.error = "CONNECTION_LOST"; it.call?.cancel(); it.job?.cancel()
    }
    changed()
  }

  fun clearFinished() {
    items.values.filter { !it.active }.forEach { items.remove(it.id) }
    changed()
  }

  fun find(id: String) = items[id]

  private fun end(item: TransferItem, e: Throwable) {
    if (!item.active) return // already cancelled or failed by a message; keep that reason
    val code = when (e) {
      is ApiError -> e.code
      is SourceGone -> "SOURCE_MISSING"
      is SizeMismatch -> if (item.incoming) "SIZE_MISMATCH" else "SOURCE_CHANGED" // our file changed while sending
      is Unwritable -> "FOLDER_NOT_WRITABLE"
      is kotlinx.coroutines.CancellationException -> "CANCELLED"
      else -> "CONNECTION_LOST"
    }
    if (code == "CANCELLED") item.state = "cancelled" else { item.state = "failed"; item.error = code }
    if (code != "CONNECTION_LOST" && code != "CANCELLED") {
      connection(item.pcId)?.send(Envelope.create(MessageTypes.TRANSFER_FAILED, JSONObject().put("transferId", item.id).put("code", code)))
    }
    changed()
  }

  private fun fail(item: TransferItem, code: String) {
    item.state = "failed"; item.error = code; changed()
  }

  private inline fun copy(input: InputStream, size: Long, digest: MessageDigest, item: TransferItem, write: (ByteArray, Int) -> Unit) {
    val buf = ByteArray(BUFFER)
    var total = 0L
    while (true) {
      val n = input.read(buf)
      if (n < 0) break
      total += n
      if (total > size) throw SizeMismatch()
      digest.update(buf, 0, n)
      write(buf, n)
      item.done.addAndGet(n.toLong())
    }
    if (total != size) throw SizeMismatch()
  }

  private fun execute(c: PcConnection, item: TransferItem, req: Request): okhttp3.Response {
    val call = c.http.newCall(req)
    item.call = call
    if (!item.active) call.cancel()
    val res = call.execute()
    if (!res.isSuccessful) {
      val code = runCatching { JSONObject(res.body?.string().orEmpty()).getString("code") }.getOrDefault("FAILED")
      res.close()
      throw ApiError(code)
    }
    return res
  }

  private fun post(c: PcConnection, path: String, body: JSONObject, waitSeconds: Long = 0) {
    val req = (c.request(path) ?: throw Lost()).post(body.toString().toRequestBody(JSON)).build()
    val client = if (waitSeconds > 0) c.http.newBuilder().readTimeout(waitSeconds, TimeUnit.SECONDS).build() else c.http
    val res = client.newCall(req).execute()
    res.use {
      if (!it.isSuccessful) throw ApiError(runCatching { JSONObject(it.body?.string().orEmpty()).getString("code") }.getOrDefault("FAILED"))
    }
  }

  private fun describe(uri: Uri): Source? = try {
    val r = context.contentResolver
    var name: String? = null
    var size = -1L
    var indexed = -1L
    r.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { cur ->
      if (cur.moveToFirst()) {
        name = cur.getString(0)
        if (!cur.isNull(1)) indexed = cur.getLong(1)
      }
    }
    // The file's own length first: MediaStore's SIZE goes stale when a file is rewritten outside it.
    size = r.openAssetFileDescriptor(uri, "r")?.use { it.length } ?: -1
    if (size < 0) size = indexed
    if (size < 0) size = r.openInputStream(uri)?.use { s -> var n = 0L; val b = ByteArray(BUFFER); while (true) { val k = s.read(b); if (k < 0) break; n += k }; n } ?: -1
    val safeName = FileNames.split(name ?: uri.lastPathSegment ?: "file").second
    if (size < 0) null else Source(uri, safeName, size, r.getType(uri) ?: mimeOf(safeName))
  } catch (e: Exception) {
    null // revoked, deleted or unreadable: skip it
  }

  private fun mimeOf(name: String) =
    MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: "application/octet-stream"

  private fun hex(b: ByteArray) = b.joinToString("") { "%02x".format(it) }

  private class ApiError(val code: String) : IOException(code)
  private class SourceGone : IOException()
  private class SizeMismatch : IOException()
  private class Unwritable : IOException()
  private class Lost : IOException()
}

/** Safe names for MediaStore (SPEC section 7): no "..", no control characters, folders kept. */
object FileNames {
  private val INVALID = Regex("[\\u0000-\\u001f<>:\"|?*\\\\]")

  /** "photos/beach.jpg" to ("/photos", "beach.jpg"). The folder part is relative to Download/CopyFerry. */
  fun split(relativePath: String): Pair<String, String> {
    val parts = relativePath.split('/', '\\')
      .map { it.replace(INVALID, "").trim().trimEnd('.', ' ') }
      .filter { it.isNotEmpty() && it != "." && it != ".." }
      .takeLast(16)
      .map { if (it.length > 120) it.take(100) + it.substringAfterLast('.', "").take(20).let { e -> if (e.isEmpty()) "" else ".$e" } else it }
    if (parts.isEmpty()) return "" to "file"
    val dir = parts.dropLast(1).joinToString("") { "/$it" }
    return dir to parts.last()
  }
}
