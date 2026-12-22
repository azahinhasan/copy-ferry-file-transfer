using Microsoft.Data.Sqlite;

namespace CopyFerry.Core.Storage;

/// <summary>SQLite file with the SPEC section 15 tables.</summary>
public sealed class Database
{
    readonly string _cs;

    public Database(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _cs = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        Migrate();
    }

    public SqliteConnection Open()
    {
        var c = new SqliteConnection(_cs);
        c.Open();
        return c;
    }

    void Migrate()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS devices (
                id TEXT PRIMARY KEY, name TEXT NOT NULL, platform TEXT NOT NULL,
                secret TEXT NOT NULL,            -- SHA-256 of the device secret, never the secret
                certFingerprint TEXT, hosts TEXT,
                pairedAt INTEGER NOT NULL, lastSeenAt INTEGER);
            CREATE TABLE IF NOT EXISTS transfers (
                id TEXT PRIMARY KEY, deviceId TEXT NOT NULL, direction TEXT NOT NULL, state TEXT NOT NULL,
                totalBytes INTEGER NOT NULL, doneBytes INTEGER NOT NULL DEFAULT 0, errorCode TEXT,
                createdAt INTEGER NOT NULL, finishedAt INTEGER);
            CREATE TABLE IF NOT EXISTS transfer_files (
                id TEXT NOT NULL, transferId TEXT NOT NULL REFERENCES transfers(id) ON DELETE CASCADE,
                relativePath TEXT NOT NULL, size INTEGER NOT NULL, mime TEXT, localPath TEXT, sha256 TEXT, state TEXT NOT NULL,
                PRIMARY KEY (transferId, id));
            CREATE TABLE IF NOT EXISTS clipboard_items (
                id TEXT PRIMARY KEY, deviceId TEXT, direction TEXT NOT NULL, text TEXT NOT NULL, hash TEXT NOT NULL,
                createdAt INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            """;
        cmd.ExecuteNonQuery();

        // v2 (redesign): pinned clips. Added in place so existing clips, history, devices and settings stay.
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('clipboard_items') WHERE name = 'pinned'";
        if ((long)cmd.ExecuteScalar()! == 0)
        {
            cmd.CommandText = "ALTER TABLE clipboard_items ADD COLUMN pinned INTEGER NOT NULL DEFAULT 0";
            cmd.ExecuteNonQuery();
        }
    }
}
