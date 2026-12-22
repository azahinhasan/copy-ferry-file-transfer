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

/**
 * QR pairing, phone side (docs/PROTOCOL.md): pin the certificate, POST the token, wait for Allow.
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

  private fun post(client: OkHttpClient, url: String, body: JSONObject): JSONObject {
    val req = Request.Builder().url(url).post(body.toString().toRequestBody(json)).build()
    try {
      client.newCall(req).execute().use { res ->
        val text = res.body?.string().orEmpty()
        if (res.isSuccessful) return JSONObject(text)
        throw PairingException(when (res.code) {
          401 -> "TOKEN_INVALID"
          403 -> "PAIRING_REJECTED"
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
