package app.copyferry.engine.service

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.text.format.Formatter
import android.content.pm.ServiceInfo
import android.net.ConnectivityManager
import android.net.Network
import android.os.IBinder
import android.util.Log
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import android.content.ClipData
import android.net.Uri
import app.copyferry.MainActivity
import app.copyferry.SendActivity
import app.copyferry.R
import app.copyferry.engine.Engine
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch

/**
 * Keeps the connection to paired PCs alive in the background (SPEC section 11).
 * Type connectedDevice, not dataSync, which Android 15+ time-limits.
 */
class ConnectionService : Service() {
  private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
  private var networkCallback: ConnectivityManager.NetworkCallback? = null

  override fun onCreate() {
    super.onCreate()
    createChannel(this)
    ServiceCompat.startForeground(this, NOTIFICATION_ID, notification(Engine.state.value),
      ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE)
    Engine.attach()
    scope.launch {
      Engine.state.collect { s ->
        if (s.pcs.isEmpty()) stopSelf()
        else getSystemService(NotificationManager::class.java).notify(NOTIFICATION_ID, notification(s))
      }
    }
    // Reconnect at once on a network change (SPEC section 6).
    networkCallback = object : ConnectivityManager.NetworkCallback() {
      override fun onAvailable(network: Network) = Engine.reconnectNow()
    }.also { getSystemService(ConnectivityManager::class.java).registerDefaultNetworkCallback(it) }
  }

  override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
    when (intent?.action) {
      ACTION_DISCONNECT -> stopSelf()
      // Picked or shared files arrive here with their read grant, so the upload outlives the activity (SPEC section 11).
      ACTION_SEND_FILES -> {
        val clip = intent.clipData
        val uris = (0 until (clip?.itemCount ?: 0)).mapNotNull { clip!!.getItemAt(it).uri }
        try { Engine.sendFiles(uris) } catch (_: app.copyferry.engine.pairing.PairingException) { }
      }
    }
    return START_STICKY
  }

  override fun onDestroy() {
    networkCallback?.let { getSystemService(ConnectivityManager::class.java).unregisterNetworkCallback(it) }
    Engine.detach()
    scope.cancel()
    super.onDestroy()
  }

  override fun onBind(intent: Intent?): IBinder? = null

  private fun notification(s: Engine.State): Notification {
    val connected = s.pcs.firstOrNull { it.status == Engine.Status.CONNECTED }
    val text = when {
      connected != null -> getString(R.string.notif_connected, connected.name)
      s.status == Engine.Status.CONNECTING -> getString(R.string.notif_connecting)
      else -> getString(R.string.notif_offline)
    }
    val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java),
      PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    val sendClip = PendingIntent.getActivity(this, 2, Intent(this, SendActivity::class.java).setAction(SendActivity.ACTION_SEND_CLIPBOARD)
      .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    // M-08: the transfer in progress shows here too.
    val moving = s.transfers.firstOrNull { it.active }
    val disconnect = PendingIntent.getService(this, 1, Intent(this, ConnectionService::class.java).setAction(ACTION_DISCONNECT),
      PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    return NotificationCompat.Builder(this, CHANNEL_ID)
      .setSmallIcon(R.drawable.ic_stat_copyferry)
      .setColor(getColor(R.color.ic_launcher_background))
      .setContentTitle(text)
      .apply {
        if (moving != null) {
          val pct = if (moving.total > 0) (moving.done.get() * 100 / moving.total).toInt() else 0
          setContentText(getString(if (moving.incoming) R.string.notif_receiving else R.string.notif_sending, Notifications.shownName(this@ConnectionService, moving), pct,
            if (moving.speed > 0) Formatter.formatShortFileSize(this@ConnectionService, moving.speed.toLong()) + "/s" else "…"))
          setProgress(100, pct, moving.state == "waiting")
        }
        if (connected != null) addAction(0, getString(R.string.notif_send_clipboard), sendClip)
      }
      .setContentIntent(open)
      .setOngoing(true)
      .setOnlyAlertOnce(true)
      .setCategory(NotificationCompat.CATEGORY_SERVICE)
      .addAction(0, getString(R.string.notif_disconnect), disconnect)
      .build()
  }

  companion object {
    private const val CHANNEL_ID = "connection"
    private const val NOTIFICATION_ID = 1
    private const val ACTION_DISCONNECT = "app.copyferry.DISCONNECT"
    private const val ACTION_SEND_FILES = "app.copyferry.SEND_FILES"

    /** Hands [uris] to the service with their read permission, so the upload keeps going after the activity closes. */
    fun sendFiles(context: Context, uris: List<Uri>): Boolean {
      if (uris.isEmpty()) return false
      val clip = ClipData.newRawUri("files", uris[0]).apply { uris.drop(1).forEach { addItem(ClipData.Item(it)) } }
      val intent = Intent(context, ConnectionService::class.java).setAction(ACTION_SEND_FILES)
        .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION).apply { clipData = clip }
      // Callers are visible activities, so a plain start is allowed; the service is already in the foreground.
      return try { context.startService(intent); true }
      catch (e: IllegalStateException) { Log.w("CopyFerry", "Send not started: ${e.javaClass.simpleName}"); false }
      catch (e: SecurityException) { Log.w("CopyFerry", "No read access to a shared file"); false } // sender gave no grant
    }

    /** Stay connected in background is off and the app left the screen. */
    fun stop(context: Context) = context.stopService(Intent(context, ConnectionService::class.java))

    fun start(context: Context) {
      try {
        ContextCompat.startForegroundService(context, Intent(context, ConnectionService::class.java))
      } catch (e: IllegalStateException) {
        // Not allowed from the background right now (Android 12+); the next app open or boot retries.
        Log.w("CopyFerry", "Connection service not started: ${e.javaClass.simpleName}")
      }
    }

    private fun createChannel(context: Context) {
      val channel = NotificationChannel(CHANNEL_ID, context.getString(R.string.notif_channel), NotificationManager.IMPORTANCE_LOW)
      context.getSystemService(NotificationManager::class.java).createNotificationChannel(channel)
    }
  }
}

/** Connect after restart (SPEC section 14, startOnBoot): the Settings switch "Connect after restart". */
class BootReceiver : BroadcastReceiver() {
  override fun onReceive(context: Context, intent: Intent) {
    if (intent.action != Intent.ACTION_BOOT_COMPLETED) return
    app.copyferry.engine.Settings.init(context)
    if (!app.copyferry.engine.Settings.bootConnect) return
    Engine.init(context) // starts the service once the paired list loads
  }
}
