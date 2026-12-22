package app.copyferry.engine.net

import okhttp3.OkHttpClient
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLContext
import javax.net.ssl.X509TrustManager

/**
 * TLS pinning to the PC's self-signed certificate (SPEC section 7).
 * The only accepted certificate is the one whose DER SHA-256 equals the fingerprint from the QR code.
 * Hostname checks are skipped on purpose: the PC is reached by IP and the exact pin is the identity check.
 */
object Pinning {
  class PinMismatchException : CertificateException("PIN_MISMATCH")

  fun fingerprint(der: ByteArray): String =
    MessageDigest.getInstance("SHA-256").digest(der).joinToString("") { "%02x".format(it) }

  fun matches(der: ByteArray, fp: String): Boolean = MessageDigest.isEqual(
    fingerprint(der).toByteArray(), fp.lowercase().toByteArray())

  fun trustManager(fp: String) = object : X509TrustManager {
    override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) {
      if (chain.isEmpty() || !matches(chain[0].encoded, fp)) throw PinMismatchException()
    }
    override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) = throw CertificateException()
    override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
  }

  fun client(fp: String, readTimeoutSec: Long = 30): OkHttpClient = build(trustManager(fp), readTimeoutSec)

  /**
   * Manual pairing's first request only (SPEC section 7): there is no QR code to pin from, so any certificate is
   * accepted and its fingerprint reported. The 6-digit code both users compare is derived from that fingerprint,
   * which is what authenticates it; every later request pins it with [client].
   */
  fun capturingClient(seen: (String) -> Unit): OkHttpClient = build(object : X509TrustManager {
    override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) {
      if (chain.isEmpty()) throw CertificateException()
      seen(fingerprint(chain[0].encoded))
    }
    override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) = throw CertificateException()
    override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
  }, 30)

  private fun build(tm: X509TrustManager, readTimeoutSec: Long): OkHttpClient {
    val ssl = SSLContext.getInstance("TLS").apply { init(null, arrayOf(tm), SecureRandom()) }
    return OkHttpClient.Builder()
      .sslSocketFactory(ssl.socketFactory, tm)
      .hostnameVerifier { _, _ -> true }
      .connectTimeout(5, TimeUnit.SECONDS)
      .readTimeout(readTimeoutSec, TimeUnit.SECONDS)
      .build()
  }
}
