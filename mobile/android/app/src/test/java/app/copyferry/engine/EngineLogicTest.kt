package app.copyferry.engine

import app.copyferry.engine.net.Backoff
import app.copyferry.engine.net.Envelope
import app.copyferry.engine.net.MessageTypes
import app.copyferry.engine.net.Pinning
import app.copyferry.engine.pairing.QrPayload
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/** Unit tests from SPEC section 19, against the fixtures the desktop tests use too. */
class EngineLogicTest {
  // Gradle runs unit tests from the module folder: mobile/android/app.
  private val fixtures = File("../../../shared/fixtures")

  @Test fun every_ws_fixture_parses_and_type_matches_file_name() {
    val files = File(fixtures, "ws").listFiles { f -> f.extension == "json" }!!
    assertTrue(files.isNotEmpty())
    for (f in files) assertEquals(f.nameWithoutExtension, Envelope.parse(f.readText()).type)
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

  @Test fun backoff_is_1_2_4_8_16_then_30_seconds() {
    assertEquals(listOf(1L, 2, 4, 8, 16, 30, 30), (0..6).map { Backoff.delayMs(it) / 1000 })
  }
}
