package app.copyferry.engine.net

/** Reconnect delays: 1, 2, 4, 8, 16 s, then every 30 s (SPEC section 6). */
object Backoff {
  private val steps = longArrayOf(1, 2, 4, 8, 16)
  fun delayMs(attempt: Int): Long = 1000L * (steps.getOrNull(attempt) ?: 30)
}
