package app.copyferry.engine.net

import app.copyferry.engine.pairing.PairingClient
import app.copyferry.engine.pairing.isPinMismatch
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import org.json.JSONArray
import org.json.JSONObject

enum class LinkState { CONNECTING, CONNECTED, OFFLINE }

/** Why a connection stopped for good; the UI explains it (SPEC section 17). */
enum class StopReason { UNPAIRED, UPDATE_REQUIRED }

/**
 * The control WebSocket to one paired PC (SPEC sections 5 and 6, docs/PROTOCOL.md).
 * Tries the last working address first, then the pairing addresses. Reconnects with [Backoff].
 */
class PcConnection(
  private val pcId: String,
  private val fp: String,
  private val secret: String,
  private val port: Int,
  private val addresses: () -> List<String>,
  private val hello: () -> JSONObject,
  private val listener: Listener,
) {
  interface Listener {
    fun onState(pcId: String, state: LinkState, certChanged: Boolean)
    fun onConnected(pcId: String, address: String)
    fun onStopped(pcId: String, reason: StopReason)
    fun onMessage(pcId: String, message: Envelope)
  }

  companion object {
    const val PING_MS = 15_000L
    const val DEAD_MS = PING_MS * 2 + 5_000L
    const val OPEN_TIMEOUT_MS = 8_000L
  }

  private val client = Pinning.client(fp)
  /** Same pin, for file transfers: no read timeout cut short by a slow disk on either side. */
  val http: okhttp3.OkHttpClient = client.newBuilder().readTimeout(60, java.util.concurrent.TimeUnit.SECONDS)
    .writeTimeout(60, java.util.concurrent.TimeUnit.SECONDS).build()
  @Volatile private var address: String? = null

  /** An authenticated request to the PC at the address that works now, or null while not connected. */
  fun request(path: String): Request.Builder? {
    val a = address ?: return null
    return Request.Builder().url("https://${PairingClient.hostForUrl(a)}:$port$path")
      .header("X-Device-Id", hello().getString("deviceId"))
      .header("Authorization", "Bearer $secret")
  }
  private val kick = Channel<Unit>(Channel.CONFLATED)
  private var job: Job? = null
  @Volatile private var socket: WebSocket? = null

  fun start(scope: CoroutineScope) {
    if (job?.isActive == true) return
    job = scope.launch { loop() }
  }

  fun stop() {
    job?.cancel()
    socket?.close(1000, null)
    socket = null
  }

  /** Network changed or the user tapped Try again: retry now instead of waiting. */
  fun reconnectNow() {
    kick.trySend(Unit)
  }

  fun send(message: Envelope): Boolean = socket?.send(message.toJson()) ?: false

  private sealed interface Outcome {
    data object Dropped : Outcome
    data class Refused(val certChanged: Boolean) : Outcome
    data class Stopped(val reason: StopReason) : Outcome
  }

  private suspend fun CoroutineScope.loop() {
    var attempt = 0
    var certChanged = false
    while (isActive) {
      listener.onState(pcId, LinkState.CONNECTING, certChanged)
      var wasConnected = false
      for (address in addresses()) {
        when (val o = session(address) { wasConnected = true; attempt = 0; certChanged = false }) {
          is Outcome.Stopped -> { listener.onStopped(pcId, o.reason); return }
          is Outcome.Refused -> if (o.certChanged) certChanged = true
          Outcome.Dropped -> {}
        }
        if (wasConnected) break // it worked and then dropped: start over from the best address
      }
      listener.onState(pcId, LinkState.OFFLINE, certChanged)
      if (!wasConnected) {
        withTimeoutOrNull(Backoff.delayMs(attempt)) { kick.receive() }
        attempt++
      } else {
        delay(1_000)
      }
      kick.tryReceive() // a kick during the session is already served
    }
  }

  /** One connection attempt; returns when it ends. [onOpen] runs once the socket is up. */
  private suspend fun CoroutineScope.session(address: String, onOpen: () -> Unit): Outcome {
    val opened = CompletableDeferred<Boolean>()
    val ended = CompletableDeferred<Outcome>()
    var lastReceived = System.currentTimeMillis()

    val request = Request.Builder()
      .url("wss://${PairingClient.hostForUrl(address)}:$port/v1/ws")
      .header("X-Device-Id", hello().getString("deviceId"))
      .header("Authorization", "Bearer $secret")
      .build()

    val ws = client.newWebSocket(request, object : WebSocketListener() {
      override fun onOpen(webSocket: WebSocket, response: Response) {
        opened.complete(true)
      }

      override fun onMessage(webSocket: WebSocket, text: String) {
        lastReceived = System.currentTimeMillis()
        val e = try { Envelope.parse(text) } catch (_: IllegalArgumentException) { return }
        when (e.type) {
          MessageTypes.PING -> webSocket.send(Envelope.create(MessageTypes.PONG).toJson())
          MessageTypes.PONG -> {}
          MessageTypes.HELLO -> if (e.data.optInt("protocol") != Envelope.PROTOCOL_VERSION) {
            ended.complete(Outcome.Stopped(StopReason.UPDATE_REQUIRED))
            webSocket.close(1008, "UPDATE_REQUIRED")
          }
          MessageTypes.DEVICE_UNPAIR -> ended.complete(Outcome.Stopped(StopReason.UNPAIRED))
          else -> listener.onMessage(pcId, e)
        }
      }

      override fun onClosing(webSocket: WebSocket, code: Int, reason: String) {
        webSocket.close(1000, null)
        ended.complete(when (reason) {
          "UNPAIRED" -> Outcome.Stopped(StopReason.UNPAIRED)
          "UPDATE_REQUIRED" -> Outcome.Stopped(StopReason.UPDATE_REQUIRED)
          else -> Outcome.Dropped
        })
      }

      override fun onClosed(webSocket: WebSocket, code: Int, reason: String) {
        ended.complete(Outcome.Dropped)
      }

      override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
        opened.complete(false)
        ended.complete(when {
          // The PC no longer knows this phone (unpaired while we were away).
          response?.code == 401 -> Outcome.Stopped(StopReason.UNPAIRED)
          t.isPinMismatch() -> Outcome.Refused(certChanged = true)
          else -> Outcome.Dropped
        })
      }
    })

    if (withTimeoutOrNull(OPEN_TIMEOUT_MS) { opened.await() } != true) {
      ws.cancel()
      return withTimeoutOrNull(1_000) { ended.await() }?.takeIf { it !is Outcome.Dropped } ?: Outcome.Refused(false)
    }

    socket = ws
    this@PcConnection.address = address
    onOpen()
    listener.onConnected(pcId, address)
    listener.onState(pcId, LinkState.CONNECTED, false)
    ws.send(Envelope.create(MessageTypes.HELLO, hello()).toJson())

    val pinger = launch {
      while (isActive) {
        delay(PING_MS)
        if (System.currentTimeMillis() - lastReceived > DEAD_MS) { ws.cancel(); ended.complete(Outcome.Dropped); break }
        ws.send(Envelope.create(MessageTypes.PING).toJson())
      }
    }
    try {
      return ended.await()
    } finally {
      pinger.cancel()
      socket = null
      this@PcConnection.address = null
      // close, not cancel: messages already queued (device.unpair) go out first. Dead sockets were cancelled above.
      ws.close(1000, null)
    }
  }
}

fun helloData(deviceId: String, name: String, appVersion: String): JSONObject = JSONObject()
  .put("deviceId", deviceId).put("name", name).put("appVersion", appVersion)
  .put("protocol", Envelope.PROTOCOL_VERSION).put("capabilities", JSONArray(listOf("files", "clipboard")))
