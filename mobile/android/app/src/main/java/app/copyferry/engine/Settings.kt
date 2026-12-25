package app.copyferry.engine

import android.content.Context
import android.content.SharedPreferences

/**
 * The phone's settings (REDESIGN section 5), shared by the UI (getSetting/setSetting) and the engine,
 * which reads them for notifications, offers, clipboard and background work.
 */
object Settings {
  const val THEME = "theme"                 // system | light | dark | warm
  const val HIDE_NAMES = "hideNames"        // on | off
  const val ACCEPT_FILES = "acceptFiles"    // always | ask
  const val NOTIFICATIONS = "notifications" // on | off
  const val BACKGROUND = "background"       // on | off: stay connected while the app is closed
  const val BOOT = "bootConnect"            // on | off: connect after restart
  const val CLIP_SYNC = "clipSync"          // on | off: put the PC's copies on this phone's clipboard
  const val PARALLEL = "parallel"           // 1 to 4: files this phone sends at the same time
  const val AFTER_ADDING = "afterAdding"    // send | review: picked files go at once, or wait in Ready to send
  const val ACTIVE_PC = "activePc"         // id of the PC sends go to (picked on the device chip); empty = first connected

  private val defaults = mapOf(
    THEME to "system", HIDE_NAMES to "off", ACCEPT_FILES to "always", NOTIFICATIONS to "on",
    BACKGROUND to "on", BOOT to "on", CLIP_SYNC to "on", PARALLEL to "2", AFTER_ADDING to "send", ACTIVE_PC to "",
  )

  private lateinit var prefs: SharedPreferences

  fun init(context: Context) {
    if (!::prefs.isInitialized) prefs = context.applicationContext.getSharedPreferences("settings", Context.MODE_PRIVATE)
  }

  /** Unknown keys are refused, so the UI cannot fill the file with junk. */
  fun get(key: String): String = prefs.getString(key, null) ?: defaults[key] ?: ""

  fun set(key: String, value: String) {
    if (key in defaults) prefs.edit().putString(key, value).apply()
  }

  private fun on(key: String) = get(key) == "on"

  val hideNames get() = on(HIDE_NAMES)
  val askFiles get() = get(ACCEPT_FILES) == "ask"
  val notifications get() = on(NOTIFICATIONS)
  val background get() = on(BACKGROUND)
  val bootConnect get() = on(BOOT)
  val clipSync get() = on(CLIP_SYNC)
  val parallel get() = get(PARALLEL).toIntOrNull()?.coerceIn(1, 4) ?: 2
}
