package app.copyferry.engine.pairing

import org.json.JSONObject

/** The JSON in the PC's QR code (docs/PROTOCOL.md, "Pairing"). */
data class QrPayload(
  val pcId: String,
  val name: String,
  val hosts: List<String>,
  val port: Int,
  val fp: String,
  val token: String,
) {
  companion object {
    private val HEX64 = Regex("^[0-9a-f]{64}$")
    private val HOST = Regex("^[0-9a-zA-Z.:\\-]{1,64}$")

    /** Null for anything that is not a CopyFerry v1 pairing code. */
    fun parse(text: String): QrPayload? = try {
      val o = JSONObject(text)
      val hosts = o.optJSONArray("hosts")?.let { a -> (0 until a.length()).map { a.getString(it) } }.orEmpty()
        .filter { HOST.matches(it) }
      val p = QrPayload(
        pcId = o.getString("id"),
        name = o.optString("name").ifBlank { "PC" }.take(32),
        hosts = hosts,
        port = o.getInt("port"),
        fp = o.getString("fp").lowercase(),
        token = o.getString("token"),
      )
      val ok = o.optInt("v") == 1 && p.pcId.isNotBlank() && p.hosts.isNotEmpty() &&
        p.port in 1024..65535 && HEX64.matches(p.fp) && p.token.length in 16..128
      if (ok) p else null
    } catch (e: org.json.JSONException) {
      null
    }
  }
}
