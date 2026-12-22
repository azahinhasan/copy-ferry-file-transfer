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
import app.copyferry.R
import app.copyferry.engine.transfer.TransferItem

/** "Received" notifications (UC-10): tapping opens the file, or the Downloads list for several files. */
object Notifications {
  private const val CHANNEL_FILES = "files"

  fun received(context: Context, item: TransferItem) {
    if (context.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) return
    val nm = context.getSystemService(NotificationManager::class.java)
    nm.createNotificationChannel(NotificationChannel(CHANNEL_FILES, context.getString(R.string.notif_files_channel), NotificationManager.IMPORTANCE_DEFAULT))
    val title = if (item.fileCount == 1) context.getString(R.string.notif_received_one, item.name)
      else context.getString(R.string.notif_received_many, item.fileCount)
    val notification = NotificationCompat.Builder(context, CHANNEL_FILES)
      .setSmallIcon(R.drawable.ic_stat_copyferry)
      .setContentTitle(title)
      .setContentText(context.getString(R.string.notif_received_where))
      .setContentIntent(PendingIntent.getActivity(context, item.id.hashCode(), openIntent(item),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT))
      .setAutoCancel(true)
      .build()
    nm.notify(item.id.hashCode(), notification)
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
