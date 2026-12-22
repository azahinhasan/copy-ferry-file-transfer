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

@Database(entities = [PcEntity::class], version = 1, exportSchema = false)
abstract class AppDb : RoomDatabase() {
  abstract fun pcs(): PcDao

  companion object {
    fun create(context: Context): AppDb =
      Room.databaseBuilder(context, AppDb::class.java, "copyferry.db").build()
  }
}
