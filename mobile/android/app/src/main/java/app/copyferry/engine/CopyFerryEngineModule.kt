package app.copyferry.engine

import android.content.ActivityNotFoundException
import android.net.Uri
import android.provider.OpenableColumns
import androidx.activity.ComponentActivity
import androidx.activity.result.ActivityResultLauncher
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.core.view.WindowCompat
import app.copyferry.engine.pairing.PairingException
import app.copyferry.engine.service.ConnectionService
import app.copyferry.engine.service.Notifications
import app.copyferry.engine.spec.NativeCopyFerryEngineSpec
import com.facebook.react.BaseReactPackage
import com.facebook.react.bridge.Arguments
import com.facebook.react.bridge.NativeModule
import com.facebook.react.bridge.Promise
import com.facebook.react.bridge.ReactApplicationContext
import com.facebook.react.bridge.ReadableArray
import com.facebook.react.bridge.WritableMap
import com.facebook.react.module.model.ReactModuleInfo
import com.facebook.react.module.model.ReactModuleInfoProvider
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.IOException

/** Thin bridge: forwards commands to [Engine] and pushes its state to JS. */
class CopyFerryEngineModule(context: ReactApplicationContext) : NativeCopyFerryEngineSpec(context) {
  private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)

  override fun getName() = NAME

  override fun initialize() {
    super.initialize()
    scope.launch { Engine.state.collect { emitOnStateChanged(it.toMap()) } }
  }

  override fun invalidate() {
    scope.cancel()
    super.invalidate()
  }

  override fun getState(): WritableMap = Engine.state.value.toMap()

  override fun scanAndPair(promise: Promise) {
    val activity = reactApplicationContext.currentActivity ?: return promise.reject("NO_ACTIVITY", "App is not in front")
    val options = GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build()
    GmsBarcodeScanning.getClient(activity, options).startScan()
      .addOnSuccessListener { code ->
        scope.launch {
          try { promise.resolve(Engine.pairFromQr(code.rawValue.orEmpty())) }
          catch (e: PairingException) { promise.reject(e.code, e.code) }
        }
      }
      .addOnCanceledListener { promise.reject("CANCELLED", "Scan cancelled") }
      // Usually no Google Play services: the user can type the PC address instead.
      .addOnFailureListener { promise.reject("SCANNER_UNAVAILABLE", it.message) }
  }

  override fun startManualPair(address: String, promise: Promise) {
    scope.launch {
      try { promise.resolve(Engine.startManualPair(address)) }
      catch (e: PairingException) { promise.reject(e.code, e.code) }
    }
  }

  override fun confirmManualPair(accept: Boolean, promise: Promise) {
    scope.launch {
      try { promise.resolve(Engine.confirmManualPair(accept)) }
      catch (e: PairingException) { promise.reject(e.code, e.code) }
    }
  }

  // ---- Files (M-05: Send files and the Photos, Videos, Documents, Audio shortcuts) ----

  private var pickCount = 0

  /**
   * Opens the system picker for [kind]. With [send] it sends what the user picks at once; without, the files wait
   * in the app's Ready to send list (Settings, After adding files). Resolves with the picked files (empty if cancelled).
   */
  override fun pickFiles(kind: String, send: Boolean, promise: Promise) {
    val activity = reactApplicationContext.currentActivity as? ComponentActivity ?: return promise.reject("NO_ACTIVITY", "App is not in front")
    if (!Engine.canSend()) return promise.reject("NOT_CONNECTED", "Not connected")
    activity.runOnUiThread {
      val key = "copyferry-pick-${pickCount++}"
      var launcher: ActivityResultLauncher<*>? = null
      val done = { uris: List<Uri> ->
        launcher?.unregister()
        uris.forEach(Engine::keepReadAccess)
        if (send) ConnectionService.sendFiles(activity, uris)
        promise.resolve(Arguments.createArray().apply {
          uris.forEach { u -> pushMap(Arguments.createMap().apply { putString("uri", u.toString()); putString("name", nameOf(u)) }) }
        })
      }
      val registry = activity.activityResultRegistry
      val media = when (kind) {
        "photos" -> ActivityResultContracts.PickVisualMedia.ImageOnly
        "videos" -> ActivityResultContracts.PickVisualMedia.VideoOnly
        "media" -> ActivityResultContracts.PickVisualMedia.ImageAndVideo
        else -> null
      }
      try {
        if (media != null) {
          // The Android photo picker: no storage permission, falls back to the document picker on older phones.
          registry.register(key, ActivityResultContracts.PickMultipleVisualMedia()) { done(it) }
            .also { launcher = it }.launch(PickVisualMediaRequest(media))
        } else {
          registry.register(key, ActivityResultContracts.OpenMultipleDocuments()) { done(it) }
            .also { launcher = it }.launch(MIMES[kind] ?: arrayOf("*/*"))
        }
      } catch (e: ActivityNotFoundException) {
        launcher?.unregister()
        promise.reject("NO_PICKER", "No file picker")
      }
    }
  }

  /** Sends files from the Ready to send list. false when not connected or the files cannot be read. */
  override fun sendPicked(uris: ReadableArray): Boolean {
    if (!Engine.canSend()) return false
    val list = (0 until uris.size()).mapNotNull { uris.getString(it)?.let(Uri::parse) }
    return ConnectionService.sendFiles(reactApplicationContext, list)
  }

  private fun nameOf(uri: Uri): String =
    runCatching {
      reactApplicationContext.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)
        ?.use { if (it.moveToFirst()) it.getString(0) else null }
    }.getOrNull() ?: uri.lastPathSegment ?: "file"

  override fun cancelTransfer(id: String) = Engine.transfers.cancel(id)

  override fun clearFinished() = Engine.transfers.clearFinished()

  override fun openTransfer(id: String, promise: Promise) {
    val item = Engine.transfers.find(id) ?: return promise.reject("NOT_FOUND", "Unknown transfer")
    try { reactApplicationContext.startActivity(Notifications.openIntent(item)); promise.resolve(null) }
    catch (e: ActivityNotFoundException) { promise.reject("NO_APP", "No app opens this file") }
  }

  // ---- History (M-11) ----

  override fun getHistory(promise: Promise) {
    scope.launch {
      val list = Arguments.createArray()
      Engine.history().forEach { h ->
        list.pushMap(Arguments.createMap().apply {
          putString("id", h.id)
          putString("pcId", h.pcId)
          putString("name", h.name)
          putBoolean("outgoing", h.outgoing)
          putString("state", h.state)
          putInt("fileCount", h.fileCount)
          putDouble("totalBytes", h.totalBytes.toDouble())
          putString("error", h.error.orEmpty())
          putDouble("finishedAt", h.finishedAt.toDouble())
        })
      }
      promise.resolve(list)
    }
  }

  override fun openHistory(id: String, promise: Promise) {
    scope.launch {
      val h = Engine.historyEntry(id) ?: return@launch promise.reject("MISSING", "Unknown entry")
      val uris = h.uriList().map(Uri::parse)
      val first = uris.firstOrNull { exists(it) } ?: return@launch promise.reject("MISSING", "The file was moved or deleted")
      try {
        reactApplicationContext.startActivity(Notifications.openIntent(if (uris.size == 1) first else null, h.mime))
        promise.resolve(null)
      } catch (e: ActivityNotFoundException) { promise.reject("NO_APP", "No app opens this file") }
    }
  }

  override fun retryTransfer(id: String, promise: Promise) {
    scope.launch {
      try { promise.resolve(Engine.retry(id).toDouble()) }
      catch (e: PairingException) { promise.reject(e.code, e.message) }
    }
  }

  override fun removeHistory(id: String, promise: Promise) {
    scope.launch { Engine.removeHistory(id); promise.resolve(null) }
  }

  override fun clearHistory(promise: Promise) {
    scope.launch { Engine.clearHistory(); promise.resolve(null) }
  }

  private fun exists(uri: Uri): Boolean = try {
    reactApplicationContext.contentResolver.query(uri, arrayOf(android.provider.MediaStore.MediaColumns._ID), null, null, null)
      ?.use { it.count > 0 } == true
  } catch (e: Exception) { false }

  // ---- Updates (GitHub releases) ----

  override fun getVersion(): String = app.copyferry.BuildConfig.VERSION_NAME

  override fun checkUpdate(promise: Promise) {
    scope.launch {
      try {
        val r = withContext(Dispatchers.IO) { Updates.latest() }
        val current = getVersion()
        promise.resolve(Arguments.createMap().apply {
          putString("current", current)
          putString("latest", r?.version.orEmpty())
          putBoolean("newer", r != null && Updates.isNewer(r.version, current))
        })
      } catch (e: IOException) { promise.reject("OFFLINE", e.message) }
    }
  }

  override fun installUpdate(promise: Promise) {
    val ctx = reactApplicationContext
    if (!Updates.canInstall(ctx)) {
      Updates.openInstallSetting(ctx)
      promise.reject("INSTALL_NOT_ALLOWED", "Allow installing apps, then try again")
      return
    }
    scope.launch {
      try {
        val r = withContext(Dispatchers.IO) { Updates.latest() } ?: return@launch promise.reject("OFFLINE", "No release")
        val apk = withContext(Dispatchers.IO) { Updates.download(ctx, r) }
        Updates.install(ctx, apk)
        promise.resolve(null)
      } catch (e: IOException) { promise.reject(if (e.message == "CORRUPT" || e.message == "MISSING") e.message else "OFFLINE", e.message) }
    }
  }

  // ---- Clipboard (M-10) ----

  /** Called from a button press, so the app has focus and Android lets it read. Resolves SENT, NOT_CONNECTED or NOTHING_TO_SEND. */
  override fun sendClipboard(promise: Promise) {
    promise.resolve(Engine.sendText(Engine.clipboard.read()))
  }

  override fun copyClip(id: String) = Engine.clipboard.copy(id)

  override fun deleteClip(id: String) = Engine.clipboard.delete(id)

  override fun pinClip(id: String, pinned: Boolean) = Engine.clipboard.pin(id, pinned)

  override fun sendText(text: String): String = Engine.sendText(text)

  override fun answerOffer(id: String, accept: Boolean) = Engine.transfers.answer(id, accept)

  override fun openDownloads(promise: Promise) {
    try { reactApplicationContext.startActivity(Notifications.openIntent(null, null)); promise.resolve(null) }
    catch (e: ActivityNotFoundException) { promise.reject("NO_APP", "No downloads app") }
  }

  // ---- Settings ----

  override fun getSetting(key: String): String = Settings.get(key)

  override fun setSetting(key: String, value: String) {
    Settings.set(key, value)
    if (key == Settings.BACKGROUND && value == "on") Engine.ensureService()
    if (key == Settings.PARALLEL) Engine.transfers.pump()
    Engine.refresh() // notifications and lists pick up hide names
  }

  override fun appVisible(visible: Boolean) = Engine.appVisible(visible)

  override fun setBarsDark(dark: Boolean) {
    val activity = reactApplicationContext.currentActivity ?: return
    activity.runOnUiThread {
      WindowCompat.getInsetsController(activity.window, activity.window.decorView).apply {
        isAppearanceLightStatusBars = !dark
        isAppearanceLightNavigationBars = !dark
      }
    }
  }

  override fun unpair(pcId: String, promise: Promise) {
    scope.launch { Engine.unpair(pcId); promise.resolve(null) }
  }

  override fun reconnect() {
    Engine.refresh()
    Engine.reconnectNow()
  }

  private fun Engine.State.toMap(): WritableMap = Arguments.createMap().apply {
    putString("status", status)
    putString("error", error.orEmpty())
    putInt("historyVersion", historyVersion)
    putString("active", active.orEmpty())
    putArray("transfers", Arguments.createArray().apply {
      transfers.forEach { t ->
        pushMap(Arguments.createMap().apply {
          putString("id", t.id)
          putString("pcId", t.pcId)
          putString("name", t.name)
          putBoolean("incoming", t.incoming)
          putInt("fileCount", t.fileCount)
          putString("state", t.state)
          putDouble("done", t.done.get().toDouble())
          putDouble("total", t.total.toDouble())
          putDouble("speed", t.speed)
          putString("error", t.error.orEmpty())
          putBoolean("canOpen", t.incoming && t.state == "done")
          putBoolean("asking", t.asking)
        })
      }
    })
    putArray("clips", Arguments.createArray().apply {
      clips.forEach { c ->
        pushMap(Arguments.createMap().apply {
          putString("id", c.id)
          putString("pcId", c.pcId.orEmpty())
          putString("text", if (c.text.length > 2000) c.text.take(2000) + "…" else c.text) // Copy uses the full text
          putBoolean("fromPc", c.fromPc)
          putDouble("at", c.at.toDouble())
          putBoolean("pinned", c.pinned)
        })
      }
    })
    putArray("pcs", Arguments.createArray().apply {
      pcs.forEach { pc ->
        pushMap(Arguments.createMap().apply {
          putString("id", pc.id)
          putString("name", pc.name)
          putString("status", pc.status)
          putDouble("lastSeenAt", pc.lastSeenAt?.toDouble() ?: -1.0)
        })
      }
    })
  }

  companion object {
    const val NAME = "CopyFerryEngine"

    private val MIMES = mapOf(
      "documents" to arrayOf(
        "application/pdf", "text/*", "application/rtf", "application/epub+zip",
        "application/msword", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.ms-excel", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "application/vnd.ms-powerpoint", "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        "application/vnd.oasis.opendocument.text", "application/vnd.oasis.opendocument.spreadsheet",
        "application/vnd.oasis.opendocument.presentation",
      ),
      "audio" to arrayOf("audio/*"),
      "any" to arrayOf("*/*"),
    )
  }
}

class CopyFerryEnginePackage : BaseReactPackage() {
  override fun getModule(name: String, reactContext: ReactApplicationContext): NativeModule? =
    if (name == CopyFerryEngineModule.NAME) CopyFerryEngineModule(reactContext) else null

  override fun getReactModuleInfoProvider() = ReactModuleInfoProvider {
    mapOf(CopyFerryEngineModule.NAME to ReactModuleInfo(
      CopyFerryEngineModule.NAME, CopyFerryEngineModule::class.java.name,
      false, false, false, true))
  }
}
