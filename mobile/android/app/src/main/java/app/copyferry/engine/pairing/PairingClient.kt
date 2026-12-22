package app.copyferry.engine.pairing

import app.copyferry.engine.net.Pinning
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject
import java.io.IOException

/** Error codes shown to the user; strings live in the JS strings file. */
class PairingException(val code: String) : Exception(code)

data class PairResult(val secret: String, val pcId: String, val name: String, val host: String)

/** A manual pairing waiting for the phone user to compare [code] (M-04). Every call after the first pins [fp]. */
class ManualSession(val host: String, val port: Int, val fp: String, val pairingId: String, val code: String) {
  internal val base = "https://${PairingClient.hostForUrl(host)}:$port"
}

/**
 * QR and manual pairing, phone side (docs/PROTOCOL.md): pin the certificate, POST the token, wait for Allow.
 * Blocking; call from a background thread.
 */
class PairingClient(private val deviceId: String, private val deviceName: String) {
  private val json = "application/json".toMediaType()

  fun pair(qr: QrPayload): PairResult {
    // finish waits up to 60 s for the PC user, so the read timeout must be longer.
    val client = Pinning.client(qr.fp, readTimeoutSec = 75)
    var lastError = PairingException("PC_NOT_FOUND")
    for (host in qr.hosts) {
      val base = "https://${hostForUrl(host)}:${qr.port}"
      val pairingId = try {
        post(client, "$base/v1/pair/start", JSONObject()
          .put("token", qr.token).put("deviceId", deviceId).put("name", deviceName).put("platform", "android"))
          .getString("pairingId")
      } catch (e: PairingException) {
        if (e.code == "PC_NOT_FOUND" || e.code == "CERT_CHANGED") { lastError = e; continue } // try the next address
        throw e
      }
      val done = post(client, "$base/v1/pair/finish", JSONObject().put("pairingId", pairingId))
      return PairResult(done.getString("secret"), done.getString("pcId"), done.optString("name", qr.name), host)
    }
    throw lastError
  }

  /**
   * Manual pairing up to the code (docs/PROTOCOL.md): start, send our nonce, check the PC's nonce against its
   * commitment, then derive the code from the certificate this phone actually saw.
   */
  fun startManual(address: ManualAddress): ManualSession {
    val base = "https://${hostForUrl(address.host)}:${address.port}"
    var seen: String? = null
    val start = post(Pinning.capturingClient { seen = it }, "$base/v1/pair/manual/start", JSONObject()
      .put("deviceId", deviceId).put("name", deviceName).put("platform", "android"))
    val fp = seen ?: throw PairingException("PAIRING_FAILED")
    val pairingId = start.getString("pairingId")

    val phoneNonce = ByteArray(32).also { java.security.SecureRandom().nextBytes(it) }
    val reveal = post(Pinning.client(fp), "$base/v1/pair/manual/reveal", JSONObject()
      .put("pairingId", pairingId).put("phoneNonce", PairingCode.b64(phoneNonce)))
    val pcNonce = try { PairingCode.unb64(reveal.getString("pcNonce")) } catch (e: IllegalArgumentException) { throw PairingException("PAIRING_FAILED") }
    // A PC that changed its nonce after seeing ours could steer the code; refuse.
    if (PairingCode.commitment(pcNonce) != start.getString("commitment").lowercase()) throw PairingException("PAIRING_TAMPERED")
    return ManualSession(address.host, address.port, fp, pairingId, PairingCode.compute(PairingCode.unhex(fp), pcNonce, phoneNonce))
  }

  /** The phone user confirmed the code: wait for Allow on the PC. */
  fun finishManual(s: ManualSession): PairResult {
    val done = post(Pinning.client(s.fp, readTimeoutSec = 75), "${s.base}/v1/pair/finish", JSONObject().put("pairingId", s.pairingId))
    return PairResult(done.getString("secret"), done.getString("pcId"), done.optString("name", "PC").take(32), s.host)
  }

  /** The codes differ or the user left: close the PC's dialog. Best effort. */
  fun cancelManual(s: ManualSession) {
    val req = Request.Builder().url("${s.base}/v1/pair/cancel")
      .post(JSONObject().put("pairingId", s.pairingId).toString().toRequestBody(json)).build()
    try { Pinning.client(s.fp).newCall(req).execute().close() } catch (_: IOException) { }
  }

  private fun post(client: OkHttpClient, url: String, body: JSONObject): JSONObject {
    val req = Request.Builder().url(url).post(body.toString().toRequestBody(json)).build()
    try {
      client.newCall(req).execute().use { res ->
        val text = res.body?.string().orEmpty()
        if (res.isSuccessful) return JSONObject(text)
        throw PairingException(when (res.code) {
          401 -> "TOKEN_INVALID"
          403 -> "PAIRING_REJECTED"
          409 -> "PAIRING_CLOSED"
          429 -> "TOO_MANY_ATTEMPTS"
          else -> runCatching { JSONObject(text).getString("code") }.getOrDefault("PAIRING_FAILED")
        })
      }
    } catch (e: IOException) {
      throw PairingException(if (e.isPinMismatch()) "CERT_CHANGED" else "PC_NOT_FOUND")
    } catch (e: org.json.JSONException) {
      throw PairingException("PAIRING_FAILED")
    }
  }

  companion object {
    fun hostForUrl(host: String) = if (host.contains(':')) "[$host]" else host
  }
}

/** True when the TLS handshake failed because the certificate is not the pinned one. */
fun Throwable.isPinMismatch(): Boolean =
  generateSequence(this) { it.cause }.any { it is Pinning.PinMismatchException }
