package app.copyferry

import android.content.Intent
import android.os.Bundle
import android.util.Log
import app.copyferry.engine.Engine
import app.copyferry.engine.pairing.PairingException
import com.facebook.react.ReactActivity
import com.facebook.react.ReactActivityDelegate
import com.facebook.react.defaults.DefaultReactActivityDelegate
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch

class MainActivity : ReactActivity() {

  override fun getMainComponentName(): String = "CopyFerry"

  override fun createReactActivityDelegate(): ReactActivityDelegate =
      DefaultReactActivityDelegate(this, mainComponentName)

  override fun onCreate(savedInstanceState: Bundle?) {
    super.onCreate(savedInstanceState)
    debugPair(intent)
  }

  override fun onNewIntent(intent: Intent) {
    super.onNewIntent(intent)
    debugPair(intent)
  }

  override fun onResume() {
    super.onResume()
    Engine.ensureService()
  }

  /**
   * Debug builds only: pair from QR text without a camera (emulators), e.g.
   * adb shell am start -a android.intent.action.VIEW -d "copyferry-debug://pair?data=<url-encoded QR JSON>"
   * The intent filter exists only in src/debug/AndroidManifest.xml.
   */
  private fun debugPair(intent: Intent?) {
    if (!BuildConfig.DEBUG) return
    val uri = intent?.data?.takeIf { it.scheme == "copyferry-debug" && it.host == "pair" } ?: return
    val data = uri.getQueryParameter("data") ?: return
    CoroutineScope(Dispatchers.IO).launch {
      try { Log.i("CopyFerry", "debug pair ok: ${Engine.pairFromQr(data)}") }
      catch (e: PairingException) { Log.w("CopyFerry", "debug pair failed: ${e.code}") }
    }
  }
}
