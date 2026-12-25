package app.copyferry.engine.db

import android.content.Context
import androidx.room.Dao
import androidx.room.Database
import androidx.room.Entity
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.PrimaryKey
import androidx.room.Query
import androidx.room.Room
import androidx.room.RoomDatabase
import androidx.room.migration.Migration
import androidx.sqlite.db.SupportSQLiteDatabase
import kotlinx.coroutines.flow.Flow

/** A paired PC (SPEC section 15, "devices"). The secret is encrypted with Android Keystore. */
@Entity(tableName = "devices")
data class PcEntity(
  @PrimaryKey val id: String,
  val name: String,
  val platform: String = "windows",
  val secret: ByteArray,
  val certFingerprint: String,
  /** Comma-separated addresses from pairing. */
  val hosts: String,
  val port: Int,
  /** Last address that worked; tried first (SPEC section 6). */
  val lastAddress: String?,
  val pairedAt: Long,
  val lastSeenAt: Long?,
) {
  fun hostList(): List<String> = hosts.split(',').filter { it.isNotBlank() }
}

@Dao
interface PcDao {
  @Query("SELECT * FROM devices ORDER BY pairedAt")
  fun observeAll(): Flow<List<PcEntity>>

  @Query("SELECT * FROM devices ORDER BY pairedAt")
  suspend fun all(): List<PcEntity>

  @Insert(onConflict = OnConflictStrategy.REPLACE)
  suspend fun upsert(pc: PcEntity)

  @Query("UPDATE devices SET lastAddress = :address, lastSeenAt = :now WHERE id = :id")
  suspend fun markSeen(id: String, address: String, now: Long)

  @Query("DELETE FROM devices WHERE id = :id")
  suspend fun delete(id: String)
}

/** A finished transfer (M-11). One row per transfer; the files are only kept as URIs. */
@Entity(tableName = "history")
data class HistoryEntity(
  @PrimaryKey val id: String,
  val pcId: String,
  val outgoing: Boolean,
  /** done | failed | cancelled */
  val state: String,
  /** First file name (one file) or top folder name (several). */
  val name: String,
  val fileCount: Int,
  val totalBytes: Long,
  val error: String?,
  val finishedAt: Long,
  /** Newline-separated. Received: the saved files. Sent: the picked files (readable until Android drops the grant). */
  val uris: String,
  val mime: String?,
) {
  fun uriList(): List<String> = uris.split('\n').filter { it.isNotBlank() }
}

@Dao
interface HistoryDao {
  // shortcut: newest 1000 only, filtered in JS; page it if people keep years of history.
  @Query("SELECT * FROM history ORDER BY finishedAt DESC LIMIT 1000")
  suspend fun all(): List<HistoryEntity>

  @Query("SELECT * FROM history WHERE id = :id")
  suspend fun get(id: String): HistoryEntity?

  @Insert(onConflict = OnConflictStrategy.REPLACE)
  suspend fun upsert(entry: HistoryEntity)

  @Query("DELETE FROM history WHERE id = :id")
  suspend fun delete(id: String)

  @Query("DELETE FROM history")
  suspend fun clear()

  @Query("SELECT * FROM history WHERE finishedAt < :before")
  suspend fun older(before: Long): List<HistoryEntity>

  @Query("DELETE FROM history WHERE finishedAt < :before")
  suspend fun prune(before: Long)
}

/** A clipboard clip (M-10). Pinned clips are kept past the 1-day limit. */
@Entity(tableName = "clipboard_items")
data class ClipEntity(
  @PrimaryKey val id: String,
  val text: String,
  val fromPc: Boolean,
  val at: Long,
  val pinned: Boolean,
  /** The PC it came from or was sent to (null for clips saved before version 4). */
  val pcId: String? = null,
)

@Dao
interface ClipDao {
  @Query("SELECT * FROM clipboard_items ORDER BY at DESC")
  suspend fun all(): List<ClipEntity>

  @Insert(onConflict = OnConflictStrategy.REPLACE)
  suspend fun upsert(clip: ClipEntity)

  @Query("DELETE FROM clipboard_items WHERE id = :id")
  suspend fun delete(id: String)

  @Query("DELETE FROM clipboard_items WHERE pinned = 0 AND at < :before")
  suspend fun prune(before: Long)
}

@Database(entities = [PcEntity::class, HistoryEntity::class, ClipEntity::class], version = 4, exportSchema = false)
abstract class AppDb : RoomDatabase() {
  abstract fun pcs(): PcDao
  abstract fun history(): HistoryDao
  abstract fun clips(): ClipDao

  companion object {
    /** Keeps paired PCs; adds the history table. */
    val MIGRATION_1_2 = object : Migration(1, 2) {
      override fun migrate(db: SupportSQLiteDatabase) {
        db.execSQL(
          "CREATE TABLE IF NOT EXISTS `history` (`id` TEXT NOT NULL, `pcId` TEXT NOT NULL, `outgoing` INTEGER NOT NULL, " +
            "`state` TEXT NOT NULL, `name` TEXT NOT NULL, `fileCount` INTEGER NOT NULL, `totalBytes` INTEGER NOT NULL, " +
            "`error` TEXT, `finishedAt` INTEGER NOT NULL, `uris` TEXT NOT NULL, `mime` TEXT, PRIMARY KEY(`id`))",
        )
      }
    }

    /** Keeps PCs and history; adds saved clips with their pinned flag (redesign). */
    val MIGRATION_2_3 = object : Migration(2, 3) {
      override fun migrate(db: SupportSQLiteDatabase) {
        db.execSQL(
          "CREATE TABLE IF NOT EXISTS `clipboard_items` (`id` TEXT NOT NULL, `text` TEXT NOT NULL, `fromPc` INTEGER NOT NULL, " +
            "`at` INTEGER NOT NULL, `pinned` INTEGER NOT NULL, PRIMARY KEY(`id`))",
        )
      }
    }

    /** Keeps everything; clips remember their PC, so lists can show one PC at a time. */
    val MIGRATION_3_4 = object : Migration(3, 4) {
      override fun migrate(db: SupportSQLiteDatabase) {
        db.execSQL("ALTER TABLE `clipboard_items` ADD COLUMN `pcId` TEXT")
      }
    }

    fun create(context: Context): AppDb =
      Room.databaseBuilder(context, AppDb::class.java, "copyferry.db").addMigrations(MIGRATION_1_2, MIGRATION_2_3, MIGRATION_3_4).build()
  }
}
