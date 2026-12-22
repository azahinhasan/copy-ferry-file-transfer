package app.copyferry.engine.net

import org.json.JSONObject
import java.util.UUID

/** One WebSocket message: {"type","id","ts","data"} (docs/PROTOCOL.md). */
data class Envelope(val type: String, val id: String, val ts: Long, val data: JSONObject) {
  fun toJson(): String =
    JSONObject().put("type", type).put("id", id).put("ts", ts).put("data", data).toString()

  companion object {
    const val PROTOCOL_VERSION = 1

    fun create(type: String, data: JSONObject = JSONObject()) =
      Envelope(type, UUID.randomUUID().toString(), System.currentTimeMillis(), data)

    /** Throws [IllegalArgumentException] for anything that is not a valid envelope. */
    fun parse(text: String): Envelope {
      val o = try { JSONObject(text) } catch (e: org.json.JSONException) { throw IllegalArgumentException("Not JSON", e) }
      val type = o.optString("type")
      val id = o.optString("id")
      require(type.isNotEmpty() && id.isNotEmpty()) { "Missing type or id" }
      return Envelope(type, id, o.optLong("ts"), o.optJSONObject("data") ?: JSONObject())
    }
  }
}

object MessageTypes {
  const val HELLO = "hello"
  const val PING = "ping"
  const val PONG = "pong"
  const val DEVICE_UNPAIR = "device.unpair"
  const val CLIPBOARD_PUSH = "clipboard.push"
  const val TRANSFER_OFFER = "transfer.offer"
  const val TRANSFER_REJECT = "transfer.reject"
  const val TRANSFER_CANCEL = "transfer.cancel"
  const val TRANSFER_DONE = "transfer.done"
  const val TRANSFER_FAILED = "transfer.failed"
}
