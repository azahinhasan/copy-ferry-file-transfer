package app.copyferry

import android.app.Activity
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.widget.Toast
import androidx.core.content.IntentCompat
import app.copyferry.engine.Engine
import app.copyferry.engine.service.ConnectionService

/**
 * Invisible, short-lived (SPEC section 10, UC-09 and UC-15). Handles:
 * - the share sheet: files (SEND, SEND_MULTIPLE) and text (SEND with EXTRA_TEXT)
 * - "Send to PC" in the text selection menu (PROCESS_TEXT)
 * - the notification's "Send clipboard" action, which reads only once this window has focus.
 * Works with the main app closed: the engine lives in the process, not in React Native.
 */
class SendActivity : Activity() {
  private var waitingForFocus = false

  override fun onCreate(savedInstanceState: Bundle?) {
    super.onCreate(savedInstanceState)
    Engine.init(this)
    Engine.ensureService()
    when (intent?.action) {
      ACTION_SEND_CLIPBOARD -> waitingForFocus = true // Android allows the read only with focus
      Intent.ACTION_PROCESS_TEXT -> finishWith(Engine.sendText(intent.getCharSequenceExtra(Intent.EXTRA_PROCESS_TEXT)?.toString()))
      Intent.ACTION_SEND -> {
        val stream = IntentCompat.getParcelableExtra(intent, Intent.EXTRA_STREAM, Uri::class.java)
        if (stream != null) sendFiles(listOf(stream))
        else finishWith(Engine.sendText(intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString()))
      }
      Intent.ACTION_SEND_MULTIPLE ->
        sendFiles(IntentCompat.getParcelableArrayListExtra(intent, Intent.EXTRA_STREAM, Uri::class.java).orEmpty())
      else -> finish()
    }
  }

  override fun onWindowFocusChanged(hasFocus: Boolean) {
    super.onWindowFocusChanged(hasFocus)
    if (hasFocus && waitingForFocus) {
      waitingForFocus = false
      finishWith(Engine.sendText(Engine.clipboard.read()))
    }
  }

  private fun sendFiles(uris: List<Uri>) {
    if (Engine.state.value.status != Engine.Status.CONNECTED) return finishWith("NOT_CONNECTED")
    if (uris.isEmpty()) return finishWith("NOTHING_TO_SEND")
    if (ConnectionService.sendFiles(this, uris)) toast(getString(R.string.toast_sent_files, uris.size)) // passes on our read grant
    else toast(getString(R.string.toast_cannot_read))
    finish()
  }

  private fun finishWith(result: String) {
    toast(getString(when (result) {
      "SENT" -> R.string.toast_sent_text
      "NOT_CONNECTED" -> R.string.toast_not_connected
      else -> R.string.toast_nothing
    }))
    finish()
  }

  private fun toast(text: String) = Toast.makeText(applicationContext, text, Toast.LENGTH_SHORT).show()

  companion object {
    const val ACTION_SEND_CLIPBOARD = "app.copyferry.SEND_CLIPBOARD"
  }
}
