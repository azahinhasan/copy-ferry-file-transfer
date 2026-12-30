package app.copyferry.engine

import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import app.copyferry.BuildConfig
import android.net.Uri
import app.copyferry.engine.clipboard.ClipItem
import app.copyferry.engine.clipboard.ClipStore
import app.copyferry.engine.clipboard.ClipboardSync
import app.copyferry.engine.db.AppDb
import app.copyferry.engine.db.ClipEntity
import app.copyferry.engine.db.HistoryEntity
import app.copyferry.engine.db.PcEntity
import app.copyferry.engine.net.Discovery
import app.copyferry.engine.net.Envelope
import app.copyferry.engine.net.LinkState
import app.copyferry.engine.net.MessageTypes
import app.copyferry.engine.net.PcConnection
import app.copyferry.engine.net.StopReason
import app.copyferry.engine.net.helloData
import app.copyferry.engine.pairing.ManualAddress
import app.copyferry.engine.pairing.ManualSession
import app.copyferry.engine.pairing.PairResult
import app.copyferry.engine.pairing.PairingClient
import app.copyferry.engine.pairing.PairingException
import app.copyferry.engine.pairing.QrPayload
import app.copyferry.engine.security.SecretBox
import app.copyferry.engine.service.ConnectionService
import app.copyferry.engine.service.Notifications
import app.copyferry.engine.transfer.TransferItem
import app.copyferry.engine.transfer.Transfers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap

/**
 * The phone engine (SPEC section 3): pairing, connections, storage.
 * Lives in the app process, not in React Native, so it keeps working with the UI closed.
 * JavaScript only reads [state] and sends commands.
 */
object Engine {
  /** Connection states from SPEC section 6. "searching" arrives with mDNS in M7. */
  object Status {
    const val UNPAIRED = "unpaired"
    const val CONNECTING = "connecting"
    const val CONNECTED = "connected"
    const val OFFLINE = "offline"
  }

  data class Pc(val id: String, val name: String, val status: String, val lastSeenAt: Long?)

  /** [error] is a code the UI turns into a message: LOCAL_NETWORK_DENIED, CERT_CHANGED, UPDATE_REQUIRED, UNPAIRED_BY_PC. */
  data class State(
    val status: String,
    val pcs: List<Pc>,
    val error: String?,
    val transfers: List<TransferItem> = emptyList(),
    val clips: List<ClipItem> = emptyList(),
    // TransferItem is mutable and the list holds the same objects, so without this a progress-only change compares equal and StateFlow drops it.
    val seq: Long = 0,
    /** Goes up whenever history changes, so the History screen knows to reload it. */
    val historyVersion: Int = 0,
    /** The PC sends go to (see activeId). */
    val active: String? = null,
  )

  private lateinit var app: Context
  private lateinit var db: AppDb
  private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
  /** Keep transfer history 30 days (the SPEC default). */
  private const val HISTORY_DAYS = 30

  private val _state = MutableStateFlow(State(Status.UNPAIRED, emptyList(), null))
  val state: StateFlow<State> = _state

  @Volatile private var pcs: List<PcEntity> = emptyList()
  @Volatile private var attached = false
  @Volatile private var stickyError: String? = null
  private val links = ConcurrentHashMap<String, LinkState>()
  private val certChanged = ConcurrentHashMap<String, Boolean>()
  private val connections = ConcurrentHashMap<String, PcConnection>()
  /** Where discovery last heard each PC; tried first, because the saved addresses go stale when the router gives the PC a new one. */
  private val hints = ConcurrentHashMap<String, String>()
  private val discovery = Discovery { pcId, address ->
    if (pcs.any { it.id == pcId } && links[pcId] != LinkState.CONNECTED) {
      hints[pcId] = address
      connections[pcId]?.reconnectNow()
    }
  }

  /** Asks the LAN where each PC that is not connected has gone. */
  private fun askAround() = pcs.filter { links[it.id] != LinkState.CONNECTED }.forEach { discovery.ask(scope, it.id, it.port) }
  lateinit var transfers: Transfers; private set
  lateinit var clipboard: ClipboardSync; private set
  private var ticker: Job? = null
  @Volatile private var historyVersion = 0

  val deviceId: String by lazy {
    val prefs = app.getSharedPreferences("engine", Context.MODE_PRIVATE)
    prefs.getString("deviceId", null) ?: UUID.randomUUID().toString().also { prefs.edit().putString("deviceId", it).apply() }
  }

  /** Default device name: the phone model (SPEC section 14). */
  val deviceName: String get() = Build.MODEL.take(32)

  fun init(context: Context) {
    if (::app.isInitialized) return
    app = context.applicationContext
    Settings.init(app)
    db = AppDb.create(app)
    transfers = Transfers(app, scope, { connections[it] }, ::onTransfersChanged, { Notifications.received(app, it) }, { Notifications.asked(app, it) })
    clipboard = ClipboardSync(app, clipStore, { Settings.clipSync }, ::publish)
    scope.launch { clipboard.load(db.clips().all().map { ClipItem(it.id, it.text, it.fromPc, it.at, it.pinned, it.pcId) }) }
    scope.launch {
      val before = System.currentTimeMillis() - HISTORY_DAYS * 86_400_000L
      val old = db.history().older(before)
      db.history().prune(before)
      releaseReadAccess(old)
    }
    scope.launch {
      db.pcs().observeAll().collect { list ->
        pcs = list
        if (attached) syncConnections()
        publish()
        if (list.isNotEmpty()) ensureService()
      }
    }
  }

  /** Starts the foreground service if anything is paired. Safe to call often. */
  fun ensureService() {
    if (!visible && !Settings.background) return
    if (pcs.isNotEmpty() && !attached) ConnectionService.start(app)
  }

  @Volatile private var visible = true

  /**
   * The app came to the front or left it. With "Stay connected in background" off, the connection stops
   * when the app leaves, unless a transfer is still running.
   */
  fun appVisible(shown: Boolean) {
    visible = shown
    if (shown) ensureService()
    else if (!Settings.background && attached && !transfers.anyActive()) ConnectionService.stop(app)
  }

  /** Clips are written to Room off the caller's thread. */
  private val clipStore = object : ClipStore {
    override fun save(item: ClipItem) { scope.launch { db.clips().upsert(ClipEntity(item.id, item.text, item.fromPc, item.at, item.pinned, item.pcId)) } }
    override fun delete(id: String) { scope.launch { db.clips().delete(id) } }
    override fun prune(before: Long) { scope.launch { db.clips().prune(before) } }
  }

  /** Pairs from the QR code text. Returns the PC name, or throws [PairingException]. */
  suspend fun pairFromQr(text: String): String = withContext(Dispatchers.IO) {
    if (!hasLocalNetworkPermission()) throw PairingException("LOCAL_NETWORK_DENIED")
    val qr = QrPayload.parse(text) ?: throw PairingException("NOT_A_COPYFERRY_CODE")
    save(PairingClient(deviceId, deviceName).pair(qr), qr.fp, qr.hosts, qr.port)
  }

  @Volatile private var manual: ManualSession? = null

  /** Manual pairing (no camera), step 1. Returns the 6-digit code to compare with the PC, or throws [PairingException]. */
  suspend fun startManualPair(address: String): String = withContext(Dispatchers.IO) {
    if (!hasLocalNetworkPermission()) throw PairingException("LOCAL_NETWORK_DENIED")
    val addr = ManualAddress.parse(address) ?: throw PairingException("BAD_ADDRESS")
    confirmManualPair(false) // drop an earlier attempt
    PairingClient(deviceId, deviceName).startManual(addr).also { manual = it }.code
  }

  /** Step 2: [accept] when the codes match. Returns the PC name ("" when cancelled), or throws [PairingException]. */
  suspend fun confirmManualPair(accept: Boolean): String = withContext(Dispatchers.IO) {
    val s = manual ?: return@withContext ""
    manual = null
    val client = PairingClient(deviceId, deviceName)
    if (!accept) { client.cancelManual(s); return@withContext "" }
    save(client.finishManual(s), s.fp, listOf(s.host), s.port)
  }

  private suspend fun save(result: PairResult, fp: String, hosts: List<String>, port: Int): String {
    db.pcs().upsert(PcEntity(
      id = result.pcId, name = result.name, secret = SecretBox.seal(result.secret.toByteArray()),
      certFingerprint = fp, hosts = hosts.joinToString(","), port = port,
      lastAddress = result.host, pairedAt = System.currentTimeMillis(), lastSeenAt = null))
    stickyError = null
    return result.name
  }

  // ---- Files and clipboard (SPEC sections 9 and 10) ----

  /** The PC picked on the device chip, else the first connected, else the first paired. */
  private fun activeId(): String? =
    pcs.firstOrNull { it.id == Settings.get(Settings.ACTIVE_PC) }?.id
      ?: pcs.firstOrNull { links[it.id] == LinkState.CONNECTED }?.id ?: pcs.firstOrNull()?.id

  /** Where files and Send clipboard go: the active PC while it is connected. Never another PC. */
  private fun targetId(): String? = activeId()?.takeIf { links[it] == LinkState.CONNECTED }
  private fun target(): PcConnection? = targetId()?.let { connections[it] }
  fun canSend() = targetId() != null

  /** Picker or share sheet. Returns how many files will go, or throws [PairingException] NOT_CONNECTED. */
  fun sendFiles(uris: List<Uri>): Int {
    val pc = targetId() ?: throw PairingException("NOT_CONNECTED")
    return transfers.send(pc, uris)
  }

  // ---- History (M-11) ----

  suspend fun history(): List<HistoryEntity> = db.history().all()

  suspend fun historyEntry(id: String): HistoryEntity? = db.history().get(id)

  /** Retry a failed send: the same files again. Returns how many could still be read; throws NOT_CONNECTED. */
  suspend fun retry(id: String): Int = withContext(Dispatchers.IO) {
    val entry = db.history().get(id) ?: return@withContext 0
    sendFiles(entry.uriList().map(Uri::parse)) // reads file details, so off the main thread
  }

  /** Removes the entry only; received files stay in Download/CopyFerry. */
  suspend fun removeHistory(id: String) {
    val entry = db.history().get(id)
    db.history().delete(id)
    releaseReadAccess(listOfNotNull(entry))
    historyChanged()
  }

  suspend fun clearHistory() {
    db.history().clear()
    // Only history keeps persisted grants, so all of them can go.
    app.contentResolver.persistedUriPermissions.forEach { release(it.uri) }
    historyChanged()
  }

  /** Files picked in the app stay readable after restarts and reboots, so Retry still works. Share-sheet files can't be kept. */
  fun keepReadAccess(uri: Uri) {
    try { app.contentResolver.takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION) }
    catch (e: SecurityException) { } // not persistable (e.g. shared from another app)
  }

  /** Gives back the read access of removed sent entries, unless another entry (a retry) still uses the file. */
  private suspend fun releaseReadAccess(removed: List<HistoryEntity>) {
    val gone = removed.filter { it.outgoing }.flatMap { it.uriList() }.toSet()
    if (gone.isEmpty()) return
    val still = db.history().all().flatMap { it.uriList() }.toSet()
    (gone - still).forEach { release(Uri.parse(it)) }
  }

  private fun release(uri: Uri) {
    try { app.contentResolver.releasePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION) }
    catch (e: SecurityException) { }
  }

  private fun historyChanged() {
    historyVersion++
    publish()
  }

  /** SENT, NOT_CONNECTED or NOTHING_TO_SEND. Offline items are never queued (SPEC section 10). */
  fun sendText(text: String?): String {
    val id = targetId() ?: return "NOT_CONNECTED"
    val c = connections[id] ?: return "NOT_CONNECTED"
    val data = clipboard.outgoing(text, id) ?: return "NOTHING_TO_SEND"
    return if (c.send(Envelope.create(MessageTypes.CLIPBOARD_PUSH, data))) "SENT" else "NOT_CONNECTED"
  }

  private fun onTransfersChanged() {
    val finished = transfers.takeFinished()
    if (finished.isNotEmpty()) scope.launch {
      finished.forEach { t ->
        db.history().upsert(HistoryEntity(t.id, t.pcId, !t.incoming, t.state, t.name, t.fileCount, t.total, t.error,
          System.currentTimeMillis(), t.uris.joinToString("\n"), t.savedMime))
      }
      historyChanged()
    }
    publish()
    // While anything moves, refresh progress at most 4 times a second (SPEC section 9).
    if (transfers.anyActive() && ticker?.isActive != true) {
      ticker = scope.launch {
        while (transfers.anyActive()) {
          val now = System.currentTimeMillis()
          transfers.all().forEach { it.sampleSpeed(now) }
          publish()
          delay(250)
        }
        publish()
      }
    }
  }

  /** Tells the PC (if connected), then forgets it (SPEC section 7). */
  suspend fun unpair(pcId: String) = withContext(Dispatchers.IO) {
    connections.remove(pcId)?.let { it.send(Envelope.create(MessageTypes.DEVICE_UNPAIR)); it.stop() }
    db.pcs().delete(pcId)
  }

  fun reconnectNow() {
    ensureService()
    connections.values.forEach { it.reconnectNow() }
    askAround()
  }

  // Called by ConnectionService.
  internal fun attach() {
    attached = true
    discovery.start(scope)
    syncConnections()
  }

  internal fun detach() {
    attached = false
    discovery.stop()
    connections.values.forEach { it.stop() }
    connections.clear()
    links.clear()
    publish()
  }

  private fun syncConnections() {
    val ids = pcs.map { it.id }.toSet()
    connections.keys.filter { it !in ids }.forEach { id -> connections.remove(id)?.stop(); links.remove(id) }
    for (pc in pcs) {
      if (connections.containsKey(pc.id)) continue
      val secret = try { String(SecretBox.open(pc.secret)) } catch (e: Exception) {
        stickyError = "PAIR_AGAIN"; continue // Keystore key lost (e.g. restored backup)
      }
      val c = PcConnection(pc.id, pc.certFingerprint, secret, pc.port,
        addresses = { pcs.firstOrNull { it.id == pc.id }?.let { p -> listOfNotNull(hints[pc.id], p.lastAddress) + p.hostList() }?.distinct().orEmpty() },
        hello = { helloData(deviceId, deviceName, BuildConfig.VERSION_NAME) },
        listener = connectionListener)
      connections[pc.id] = c
      c.start(scope)
    }
  }

  private val connectionListener = object : PcConnection.Listener {
    override fun onState(pcId: String, state: LinkState, certChanged: Boolean) {
      if (state != LinkState.CONNECTED && links[pcId] == LinkState.CONNECTED) transfers.onOffline(pcId)
      links[pcId] = state
      this@Engine.certChanged[pcId] = certChanged
      if (state == LinkState.OFFLINE) askAround() // every known address failed: the PC may have a new one
      publish()
    }

    override fun onConnected(pcId: String, address: String) {
      scope.launch { db.pcs().markSeen(pcId, address, System.currentTimeMillis()) }
    }

    override fun onStopped(pcId: String, reason: StopReason) {
      connections.remove(pcId)
      links.remove(pcId)
      when (reason) {
        StopReason.UNPAIRED -> { stickyError = "UNPAIRED_BY_PC"; scope.launch { db.pcs().delete(pcId) } }
        StopReason.UPDATE_REQUIRED -> stickyError = "UPDATE_REQUIRED"
      }
      publish()
    }

    override fun onMessage(pcId: String, message: Envelope) {
      when (message.type) {
        MessageTypes.CLIPBOARD_PUSH -> clipboard.onRemote(pcId, message.data)
        MessageTypes.TRANSFER_OFFER -> transfers.onOffer(pcId, message.data)
        MessageTypes.TRANSFER_CANCEL, MessageTypes.TRANSFER_FAILED -> transfers.onRemoteEnd(message.type, message.data)
      }
    }
  }

  // Synchronized: threads publish at the same moment (connected + "last seen" saved), and a snapshot built from
  // older state must not be the one that lands last, or the screen says offline while the link is up.
  @Synchronized private fun publish() {
    val list = pcs.map { pc ->
      val s = when (links[pc.id]) {
        LinkState.CONNECTED -> Status.CONNECTED
        LinkState.CONNECTING -> Status.CONNECTING
        else -> Status.OFFLINE
      }
      Pc(pc.id, pc.name, s, pc.lastSeenAt)
    }
    val status = when {
      list.isEmpty() -> Status.UNPAIRED
      list.any { it.status == Status.CONNECTED } -> Status.CONNECTED
      list.any { it.status == Status.CONNECTING } -> Status.CONNECTING
      else -> Status.OFFLINE
    }
    val error = when {
      !hasLocalNetworkPermission() -> "LOCAL_NETWORK_DENIED"
      stickyError != null -> stickyError
      status != Status.CONNECTED && certChanged.values.any { it } -> "CERT_CHANGED"
      else -> null
    }
    _state.value = State(status, list, error, transfers.all(), clipboard.all(), _state.value.seq + 1, historyVersion, activeId())
  }

  /** Android 17 (API 37) gates LAN access behind a runtime permission (SPEC section 11). */
  fun hasLocalNetworkPermission(): Boolean =
    Build.VERSION.SDK_INT < 37 ||
      app.checkSelfPermission("android.permission.ACCESS_LOCAL_NETWORK") == PackageManager.PERMISSION_GRANTED

  /** Re-reads permission state, e.g. after the user returns from system settings. */
  fun refresh() = publish()
}
