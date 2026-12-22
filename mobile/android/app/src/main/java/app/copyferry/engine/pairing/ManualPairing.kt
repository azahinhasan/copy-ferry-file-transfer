package app.copyferry.engine.pairing

import java.nio.ByteBuffer
import java.security.MessageDigest
import java.util.Base64

/** The 6 digits both screens show in manual pairing (SPEC section 7, docs/PROTOCOL.md). */
object PairingCode {
  fun commitment(pcNonce: ByteArray): String = hex(sha256(pcNonce))

  /** First 4 bytes of SHA256(fp || pcNonce || phoneNonce), big-endian unsigned, mod 1 000 000. */
  fun compute(certFingerprint: ByteArray, pcNonce: ByteArray, phoneNonce: ByteArray): String {
    val h = sha256(certFingerprint + pcNonce + phoneNonce)
    val n = ByteBuffer.wrap(h, 0, 4).int.toLong() and 0xffffffffL
    return "%06d".format(n % 1_000_000)
  }

  private fun sha256(b: ByteArray) = MessageDigest.getInstance("SHA-256").digest(b)
  fun hex(b: ByteArray) = b.joinToString("") { "%02x".format(it) }
  fun unhex(s: String) = ByteArray(s.length / 2) { s.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
  fun b64(b: ByteArray): String = Base64.getUrlEncoder().withoutPadding().encodeToString(b)
  fun unb64(s: String): ByteArray = Base64.getUrlDecoder().decode(s)
}

/** What the user types on M-03: the address D-04 shows, e.g. `192.168.0.10`, `192.168.0.10:47821` or `[fe80::1]:47820`. */
data class ManualAddress(val host: String, val port: Int) {
  companion object {
    const val DEFAULT_PORT = 47820
    private val HOST = Regex("^[0-9a-zA-Z.:\\-]{1,64}$")

    fun parse(text: String): ManualAddress? {
      val t = text.trim()
      val (host, port) = when {
        t.startsWith("[") -> {
          val end = t.indexOf(']').takeIf { it > 0 } ?: return null
          val rest = t.substring(end + 1)
          t.substring(1, end) to if (rest.isEmpty()) DEFAULT_PORT else rest.removePrefix(":").toIntOrNull()
        }
        t.count { it == ':' } == 1 -> t.substringBefore(':') to t.substringAfter(':').toIntOrNull()
        else -> t to DEFAULT_PORT // a name, IPv4, or IPv6 without a port
      }
      if (port == null || port !in 1024..65535 || !HOST.matches(host)) return null
      return ManualAddress(host, port)
    }
  }
}
