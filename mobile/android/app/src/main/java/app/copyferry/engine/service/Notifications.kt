package app.copyferry.engine.service

import android.Manifest
import android.app.DownloadManager
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import androidx.core.app.NotificationCompat
import app.copyferry.MainActivity
import app.copyferry.R
import app.copyferry.engine.Settings
import app.copyferry.engine.transfer.TransferItem

/** "Received" notifications (UC-10): tapping opens the file, or the Downloads list for several files. */
object Notifications {
  private const val CHANNEL_FILES = "files"

  /** Off in Settings, or not allowed by Android. */
  private fun allowed(context: Context) = Settings.notifications &&
    context.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED

  private fun channel(context: Context): NotificationManager {
    val nm = context.getSystemService(NotificationManager::class.java)
    nm.createNotificationChannel(NotificationChannel(CHANNEL_FILES, context.getString(R.string.notif_files_channel), NotificationManager.IMPORTANCE_DEFAULT))
    return nm
  }

  /** The file name, or a neutral word when Hide names is on. */
  fun shownName(context: Context, item: TransferItem) =
    if (Settings.hideNames) context.getString(R.string.notif_hidden_name) else item.name

  fun received(context: Context, item: TransferItem) {
    if (!allowed(context)) return
    val nm = channel(context)
    val title = if (item.fileCount == 1) context.getString(R.string.notif_received_one, shownName(context, item))
      else context.getString(R.string.notif_received_many, item.fileCount)
    val notification = NotificationCompat.Builder(context, CHANNEL_FILES)
      .setSmallIcon(R.drawable.ic_stat_copyferry)
      .setColor(context.getColor(R.color.ic_launcher_background))
      .setContentTitle(title)
      .setContentText(context.getString(R.string.notif_received_where))
      .setContentIntent(PendingIntent.getActivity(context, item.id.hashCode(), openIntent(item),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT))
      .setAutoCancel(true)
      .build()
    nm.notify(item.id.hashCode(), notification)
  }

  /** Accept files: Ask every time. Tapping opens the app, where Accept and Reject wait. */
  fun asked(context: Context, item: TransferItem) {
    if (!allowed(context)) return
    val open = PendingIntent.getActivity(context, item.id.hashCode(), Intent(context, MainActivity::class.java)
      .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    channel(context).notify(item.id.hashCode(), NotificationCompat.Builder(context, CHANNEL_FILES)
      .setSmallIcon(R.drawable.ic_stat_copyferry)
      .setColor(context.getColor(R.color.ic_launcher_background))
      .setContentTitle(context.resources.getQuantityString(R.plurals.notif_ask, item.fileCount, item.fileCount))
      .setContentText(context.getString(R.string.notif_ask_hint))
      .setContentIntent(open)
      .setAutoCancel(true)
      .setTimeoutAfter(60_000)
      .build())
  }

  /** Opens a received file with whatever app handles it. Never run automatically (SPEC section 7), only on a tap. */
  fun openIntent(item: TransferItem): Intent = openIntent(item.savedUri, item.savedMime)

  /** One file opens in its app; null opens the Downloads list. */
  fun openIntent(uri: android.net.Uri?, mime: String?): Intent {
    return if (uri != null) Intent(Intent.ACTION_VIEW).setDataAndType(uri, mime)
      .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
    else Intent(DownloadManager.ACTION_VIEW_DOWNLOADS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
  }
}
