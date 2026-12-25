package app.copyferry.engine.clipboard

import android.content.ClipData
import android.content.ClipDescription
import android.content.ClipboardManager
import android.content.Context
import android.os.Build
import android.os.Handler
import android.os.Looper
import org.json.JSONObject
import java.security.MessageDigest
import java.util.UUID

/** [pcId]: the PC it came from or was sent to. */
data class ClipItem(val id: String, val text: String, val fromPc: Boolean, val at: Long, val pinned: Boolean = false, val pcId: String? = null)

/** Where clips are saved (Room in the app); writes may happen later, off the caller's thread. */
interface ClipStore {
  fun save(item: ClipItem)
  fun delete(id: String)
  fun prune(before: Long)
}

/**
 * Clipboard rules on the phone (SPEC section 10). Android only lets an app read the clipboard while it has focus,
 * so reading happens only from the app, the share sheet, the text selection menu or the transparent send activity.
 * Writing text from the PC works in the background.
 */
class ClipboardSync(
  private val context: Context,
  private val store: ClipStore?,
  /** Sync switch: off leaves this phone's clipboard alone when the PC copies. */
  private val applyRemote: () -> Boolean,
  private val changed: () -> Unit,
) {
  companion object {
    const val MAX_BYTES = 1024 * 1024
    private const val KEEP_MS = 24 * 60 * 60 * 1000L // clipboardHistory default: 1 day

    fun hash(text: String): String =
      MessageDigest.getInstance("SHA-256").digest(text.toByteArray()).joinToString("") { "%02x".format(it) }
  }

  private val items = mutableListOf<ClipItem>()

  /** Saved clips at startup (newest first). */
  fun load(saved: List<ClipItem>) {
    // Merged, not replaced: a clip may already have arrived while the database was being read.
    synchronized(items) {
      items.addAll(saved.filter { s -> items.none { it.id == s.id || it.text == s.text } })
      items.sortByDescending { it.at }
      prune()
    }
    changed()
  }
  @Volatile private var lastAppliedHash: String? = null

  fun all(): List<ClipItem> = synchronized(items) { prune(); items.toList() }

  /**
   * Reads the clipboard. Call only while an activity of this app has window focus, or Android returns nothing.
   * Returns null when empty, too large, or marked sensitive (password managers, SPEC section 10).
   */
  fun read(): String? {
    val cm = context.getSystemService(ClipboardManager::class.java)
    val clip = cm.primaryClip ?: return null
    val sensitive = Build.VERSION.SDK_INT >= 33 && clip.description.extras?.getBoolean(ClipDescription.EXTRA_IS_SENSITIVE) == true
    if (sensitive || clip.itemCount == 0) return null
    return clip.getItemAt(0).coerceToText(context)?.toString()?.takeIf { it.isNotEmpty() }
  }

  /** The <c>clipboard.push</c> data for [text], recording it as sent. Null when it cannot be sent. */
  fun outgoing(text: String?, pcId: String?): JSONObject? {
    if (text.isNullOrEmpty() || text.toByteArray().size > MAX_BYTES) return null
    remember(text, fromPc = false, pcId)
    return JSONObject().put("text", text).put("hash", hash(text)).put("origin", "phone")
  }

  /** Text from the PC: put it on the clipboard (clipboardApply: Automatically). */
  fun onRemote(pcId: String, data: JSONObject) {
    val text = data.optString("text")
    if (!applyRemote() || text.isEmpty() || text.toByteArray().size > MAX_BYTES) return
    val h = hash(text)
    if (h == lastAppliedHash) return // the same text twice is applied once
    lastAppliedHash = h
    remember(text, fromPc = true, pcId)
    Handler(Looper.getMainLooper()).post { put(text) }
  }

  fun copy(id: String) {
    val item = synchronized(items) { items.firstOrNull { it.id == id } } ?: return
    put(item.text)
  }

  fun delete(id: String) {
    synchronized(items) { items.removeAll { it.id == id } }
    store?.delete(id)
    changed()
  }

  fun pin(id: String, pinned: Boolean) {
    val item = synchronized(items) {
      val i = items.indexOfFirst { it.id == id }
      if (i < 0) return
      items[i].copy(pinned = pinned).also { items[i] = it }
    }
    store?.save(item)
    changed()
  }

  private fun put(text: String) {
    context.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("CopyFerry", text))
  }

  private fun remember(text: String, fromPc: Boolean, pcId: String?) {
    val item = synchronized(items) {
      // The same text moves to the top instead of repeating, and stays pinned if it was.
      val old = items.firstOrNull { it.text == text }
      if (old != null) { items.remove(old); store?.delete(old.id) }
      ClipItem(UUID.randomUUID().toString(), text, fromPc, System.currentTimeMillis(), old?.pinned == true, pcId).also {
        items.add(0, it)
        prune()
      }
    }
    store?.save(item)
    changed()
  }

  /** Unpinned clips older than a day go; at most 100 unpinned are kept. Pinned clips stay until deleted. */
  private fun prune() {
    val cutoff = System.currentTimeMillis() - KEEP_MS
    val gone = items.filter { !it.pinned && it.at < cutoff } + items.filter { !it.pinned }.drop(100)
    if (gone.isEmpty()) return
    items.removeAll(gone.toSet())
    store?.prune(cutoff)
    gone.filter { it.at >= cutoff }.forEach { store?.delete(it.id) }
  }
}
