package app.copyferry.engine

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.Settings
import androidx.core.content.FileProvider
import okhttp3.OkHttpClient
import okhttp3.Request
import java.io.File
import java.io.IOException

/**
 * In-app updates from the latest GitHub release, which carries CopyFerry-<version>.apk and CopyFerry-Setup-<version>.exe.
 * Uses github.com links, not the API: the API allows 60 calls an hour per IP, which shared IPs use up.
 * The repo must be public. Android itself checks that the new APK is signed with the same key before it installs.
 */
object Updates {
  private const val REPO = "https://github.com/azahinhasan/copy-ferry-file-transfer"

  /** "v1.2.0" in [tag], "1.2.0" in [version]. */
  data class Release(val version: String, val tag: String) {
    /** The build names its file after the version, and the release tag is "v" plus that version. */
    val apkName get() = "CopyFerry-$version.apk"
    val apkUrl get() = "$REPO/releases/download/$tag/$apkName"
  }

  /** Plain client: GitHub uses public certificates, unlike the pinned PC connection. Follows redirects. */
  private val http by lazy { OkHttpClient() }

  /** releases/latest redirects to releases/tag/v1.2.0; anything else (no release yet) is null. */
  fun fromTagUrl(url: String): Release? {
    val tag = url.substringAfter("/releases/tag/", "").substringBefore('?')
    if (tag.isEmpty()) return null
    return Release(tag.trimStart('v', 'V'), tag)
  }

  /** Major.minor.patch, numerically: 1.10.0 is newer than 1.9.2; missing parts count as 0. */
  fun isNewer(latest: String, current: String): Boolean {
    val a = latest.split('.').map { it.toIntOrNull() ?: 0 }
    val b = current.split('.').map { it.toIntOrNull() ?: 0 }
    for (i in 0 until maxOf(a.size, b.size)) {
      val x = a.getOrElse(i) { 0 }; val y = b.getOrElse(i) { 0 }
      if (x != y) return x > y
    }
    return false
  }

  /** Null when there is no release (or the repo is private). Throws IOException when offline. Blocking. */
  fun latest(): Release? {
    val req = Request.Builder().url("$REPO/releases/latest").head().header("User-Agent", "CopyFerry-Updater").build()
    http.newCall(req).execute().use { res ->
      if (res.code == 404) return null
      if (!res.isSuccessful) throw IOException("HTTP ${res.code}")
      return fromTagUrl(res.request.url.toString())
    }
  }

  /**
   * Downloads to the app's cache. Throws IOException("MISSING") when the release has no file of that name, and
   * IOException("CORRUPT"), deleting the file, when it is cut off. Blocking.
   */
  fun download(context: Context, r: Release): File {
    val file = File(context.cacheDir, "updates/${r.apkName}").apply { parentFile?.mkdirs() }
    try {
      http.newCall(Request.Builder().url(r.apkUrl).header("User-Agent", "CopyFerry-Updater").build()).execute().use { res ->
        if (res.code == 404) throw IOException("MISSING")
        if (!res.isSuccessful) throw IOException("HTTP ${res.code}")
        val body = res.body!!
        val total = body.contentLength()
        val done = body.byteStream().use { input -> file.outputStream().use { input.copyTo(it, 256 * 1024) } }
        if (done == 0L || (total > 0 && done != total)) throw IOException("CORRUPT")
      }
    } catch (e: IOException) {
      file.delete(); throw e
    }
    return file
  }

  /** Android asks once per app to allow installing apps. */
  fun canInstall(context: Context) = context.packageManager.canRequestPackageInstalls()

  fun openInstallSetting(context: Context) = context.startActivity(
    Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:${context.packageName}")).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))

  /** Hands the APK to Android's installer, which shows its own confirm. */
  fun install(context: Context, apk: File) {
    val uri = FileProvider.getUriForFile(context, "${context.packageName}.updates", apk)
    context.startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(uri, "application/vnd.android.package-archive")
      .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK))
  }
}
