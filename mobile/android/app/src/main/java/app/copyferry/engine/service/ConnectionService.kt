package app.copyferry.engine.service

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.ConnectivityManager
import android.net.Network
import android.os.IBinder
import android.util.Log
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import app.copyferry.MainActivity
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
    if (intent?.action == ACTION_DISCONNECT) stopSelf()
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
    val disconnect = PendingIntent.getService(this, 1, Intent(this, ConnectionService::class.java).setAction(ACTION_DISCONNECT),
      PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    return NotificationCompat.Builder(this, CHANNEL_ID)
      .setSmallIcon(R.drawable.ic_stat_copyferry)
      .setContentTitle(text)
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

/** Connect after restart (SPEC section 14, startOnBoot; the setting itself arrives in M7). */
class BootReceiver : BroadcastReceiver() {
  override fun onReceive(context: Context, intent: Intent) {
    if (intent.action != Intent.ACTION_BOOT_COMPLETED) return
    Engine.init(context) // starts the service once the paired list loads
  }
}
