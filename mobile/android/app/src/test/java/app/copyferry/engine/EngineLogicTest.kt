package app.copyferry.engine

import app.copyferry.engine.net.Backoff
import app.copyferry.engine.net.Discovery
import app.copyferry.engine.net.Envelope
import app.copyferry.engine.net.MessageTypes
import app.copyferry.engine.net.Pinning
import app.copyferry.engine.pairing.ManualAddress
import app.copyferry.engine.pairing.PairingCode
import app.copyferry.engine.pairing.QrPayload
import app.copyferry.engine.transfer.FileNames
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.cancel

/** Unit tests from SPEC section 19, against the fixtures the desktop tests use too. */
class EngineLogicTest {
  // Gradle runs unit tests from the module folder: mobile/android/app.
  private val fixtures = File("../../../shared/fixtures")

  /** A stand-in PC on loopback: the phone's question arrives, and the PC's answer comes back with the PC's address. */
  @Test fun discovery_asks_and_hears_where_the_pc_is() {
    val loopback = InetAddress.getLoopbackAddress()
    val pc = DatagramSocket(0, loopback).apply { soTimeout = 3000 }
    val heard = LinkedBlockingQueue<Pair<String, String>>()
    val scope = CoroutineScope(Dispatchers.IO)
    val discovery = Discovery(listenPort = 0) { id, address -> heard.add(id to address) }
    try {
      discovery.start(scope)
      discovery.ask(scope, "pc-1", pc.localPort, loopback)
      val question = DatagramPacket(ByteArray(64), 64)
      pc.receive(question)
      assertEquals("COPYFERRY?pc-1", String(question.data, 0, question.length))
      val answer = "COPYFERRY!pc-1".toByteArray()
      pc.send(DatagramPacket(answer, answer.size, question.address, question.port))
      assertEquals("pc-1" to "127.0.0.1", heard.poll(3, TimeUnit.SECONDS))
    } finally {
      discovery.stop(); pc.close(); scope.cancel()
    }
  }

  @Test fun every_ws_fixture_parses_and_type_matches_file_name() {
    val files = File(fixtures, "ws").listFiles { f -> f.extension == "json" }!!
    assertTrue(files.isNotEmpty())
    for (f in files) assertEquals(f.nameWithoutExtension, Envelope.parse(f.readText()).type)
  }

  @Test fun manual_pairing_code_matches_the_shared_fixture() {
    val o = JSONObject(File(fixtures, "pairing/manual-code.json").readText())
    val pcNonce = PairingCode.unb64(o.getString("pcNonce"))
    assertEquals(o.getString("commitment"), PairingCode.commitment(pcNonce))
    assertEquals(o.getString("code"), PairingCode.compute(
      PairingCode.unhex(o.getString("fp")), pcNonce, PairingCode.unb64(o.getString("phoneNonce"))))
  }

  @Test fun manual_address_parses_what_D04_shows() {
    assertEquals(ManualAddress("192.168.0.10", 47820), ManualAddress.parse(" 192.168.0.10 "))
    assertEquals(ManualAddress("192.168.0.10", 47821), ManualAddress.parse("192.168.0.10:47821"))
    assertEquals(ManualAddress("fe80::1", 47822), ManualAddress.parse("[fe80::1]:47822"))
    assertEquals(ManualAddress("fe80::1", 47820), ManualAddress.parse("fe80::1"))
    assertNull(ManualAddress.parse(""))
    assertNull(ManualAddress.parse("192.168.0.10:80"))
    assertNull(ManualAddress.parse("192.168.0.10:abc"))
    assertNull(ManualAddress.parse("evil.com/path"))
  }

  @Test fun received_names_stay_inside_download_copyferry() {
    assertEquals("" to "beach.jpg", FileNames.split("beach.jpg"))
    assertEquals("/photos/2025" to "beach.jpg", FileNames.split("photos/2025/beach.jpg"))
    assertEquals("/etc" to "passwd", FileNames.split("../../etc/passwd"))
    assertEquals("/C/Windows" to "a.txt", FileNames.split("C:\\Windows\\a.txt"))
    assertEquals("" to "what.txt", FileNames.split("what?.txt"))
    assertEquals("" to "file", FileNames.split("../.."))
    assertEquals("/ছবি" to "সমুদ্র.jpg", FileNames.split("ছবি/সমুদ্র.jpg"))
  }

  @Test fun hello_fixture_has_protocol_1() {
    val hello = Envelope.parse(File(fixtures, "ws/hello.json").readText())
    assertEquals(Envelope.PROTOCOL_VERSION, hello.data.getInt("protocol"))
  }

  @Test fun envelope_round_trips_and_rejects_missing_fields() {
    val e = Envelope.create(MessageTypes.PING)
    assertEquals(e.id, Envelope.parse(e.toJson()).id)
    assertThrows(IllegalArgumentException::class.java) { Envelope.parse("{}") }
    assertThrows(IllegalArgumentException::class.java) { Envelope.parse("not json") }
  }

  @Test fun qr_fixture_parses() {
    val qr = QrPayload.parse(File(fixtures, "http/pair-qr.json").readText())
    assertNotNull(qr)
    assertEquals(listOf("192.168.0.10"), qr!!.hosts)
    assertEquals(47820, qr.port)
  }

  @Test fun qr_rejects_wrong_version_bad_fingerprint_and_no_hosts() {
    val good = JSONObject(File(fixtures, "http/pair-qr.json").readText())
    assertNull(QrPayload.parse(JSONObject(good.toString()).put("v", 2).toString()))
    assertNull(QrPayload.parse(JSONObject(good.toString()).put("fp", "abc").toString()))
    assertNull(QrPayload.parse(JSONObject(good.toString()).put("hosts", org.json.JSONArray()).toString()))
    assertNull(QrPayload.parse(JSONObject(good.toString()).put("port", 80).toString()))
    assertNull(QrPayload.parse("https://example.com"))
  }

  @Test fun pinning_compares_sha256_of_der() {
    val der = "certificate bytes".toByteArray()
    val fp = Pinning.fingerprint(der)
    assertEquals(64, fp.length)
    assertTrue(Pinning.matches(der, fp))
    assertTrue(Pinning.matches(der, fp.uppercase()))
    assertFalse(Pinning.matches("other".toByteArray(), fp))
  }

  @Test fun update_reads_the_tag_redirect_and_compares_versions_numerically() {
    val r = Updates.fromTagUrl("https://github.com/o/r/releases/tag/v1.10.0")!!
    assertEquals("1.10.0", r.version)
    assertEquals("https://github.com/azahinhasan/copy-ferry-file-transfer/releases/download/v1.10.0/CopyFerry-1.10.0.apk", r.apkUrl)
    assertNull(Updates.fromTagUrl("https://github.com/o/r/releases"))
    assertTrue(Updates.isNewer("1.10.0", "1.9.2"))
    assertFalse(Updates.isNewer("1.0.0", "1.0"))
    assertFalse(Updates.isNewer("1.0.0", "1.0.1"))
  }

  @Test fun backoff_is_1_2_4_8_16_then_30_seconds() {
    assertEquals(listOf(1L, 2, 4, 8, 16, 30, 30), (0..6).map { Backoff.delayMs(it) / 1000 })
  }
}
