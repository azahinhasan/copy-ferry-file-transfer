package app.copyferry.engine.net

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import java.io.IOException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.InetSocketAddress

/**
 * Finds a paired PC whose address changed (docs/PROTOCOL.md, Discovery). The phone asks the LAN by UDP broadcast
 * and the PC answers; a PC also announces itself when it starts or its address changes. What comes back is only
 * a hint where to dial: the pinned TLS connection and the device secret still prove it is the paired PC.
 */
class Discovery(private val listenPort: Int = PORT, private val found: (pcId: String, address: String) -> Unit) {
  companion object {
    const val PORT = 47820
    const val ASK = "COPYFERRY?"
    const val HERE = "COPYFERRY!"
    private val BROADCAST: InetAddress = InetAddress.getByAddress(byteArrayOf(-1, -1, -1, -1))
  }

  @Volatile private var socket: DatagramSocket? = null

  fun start(scope: CoroutineScope) {
    if (socket != null) return
    // The fixed port hears announcements; if another app holds it, any port still hears the answers to our own questions.
    val s = try { open(listenPort) } catch (e: IOException) { try { open(0) } catch (e2: IOException) { return } }
    socket = s
    scope.launch(Dispatchers.IO) {
      val buf = ByteArray(128)
      try {
        while (true) {
          val p = DatagramPacket(buf, buf.size)
          s.receive(p)
          val text = String(p.data, 0, p.length, Charsets.US_ASCII)
          val address = p.address?.hostAddress
          if (text.startsWith(HERE) && address != null) found(text.removePrefix(HERE), address)
        }
      } catch (e: IOException) {
        // closed by stop()
      }
    }
  }

  /** "Where is PC [pcId]?" to everyone on the LAN, on the PC's own port. The answer arrives through [found]. */
  fun ask(scope: CoroutineScope, pcId: String, port: Int, to: InetAddress = BROADCAST) {
    val s = socket ?: return
    scope.launch(Dispatchers.IO) {
      val q = (ASK + pcId).toByteArray(Charsets.US_ASCII)
      try { s.send(DatagramPacket(q, q.size, to, port)) } catch (e: IOException) { } // no network right now
    }
  }

  fun stop() {
    socket?.close()
    socket = null
  }

  private fun open(port: Int) = DatagramSocket(null).apply {
    reuseAddress = true
    broadcast = true
    bind(InetSocketAddress(port))
  }
}
