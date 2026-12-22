using CopyFerry.Core.Transfers;
using Microsoft.Data.Sqlite;

namespace CopyFerry.Core.Storage;

/// <summary>One finished transfer (D-07). <see cref="FirstPath"/> is the first file's relative path, for the row title.</summary>
public sealed record HistoryEntry(
    string Id, string DeviceId, TransferDirection Direction, TransferState State,
    long TotalBytes, string? ErrorCode, DateTimeOffset FinishedAt, int FileCount, string FirstPath);

/// <summary>A file of a history entry. <see cref="LocalPath"/> is where it was saved (received) or read from (sent).</summary>
public sealed record HistoryFile(string RelativePath, long Size, string? LocalPath);

/// <summary>Finished transfers in the SPEC section 15 tables <c>transfers</c> and <c>transfer_files</c>.</summary>
public sealed class HistoryStore(Database db, TimeProvider time)
{
    /// <summary>Kept for 30 days (the SPEC default).</summary>
    public static readonly TimeSpan Keep = TimeSpan.FromDays(30);

    /// <summary>Raised after a record, delete or clear. May come from a server thread.</summary>
    public event Action? Changed;

    public void Record(Transfer t)
    {
        using (var c = db.Open())
        using (var tx = c.BeginTransaction())
        {
            Exec(c, """
                INSERT OR REPLACE INTO transfers (id, deviceId, direction, state, totalBytes, doneBytes, errorCode, createdAt, finishedAt)
                VALUES ($id, $device, $dir, $state, $total, $done, $error, $created, $finished)
                """, ("$id", t.Id), ("$device", t.DeviceId), ("$dir", t.Direction.ToString()), ("$state", t.State.ToString()),
                ("$total", t.TotalBytes), ("$done", t.DoneBytes), ("$error", (object?)t.ErrorCode ?? DBNull.Value),
                ("$created", t.CreatedAt.ToUnixTimeMilliseconds()), ("$finished", time.GetUtcNow().ToUnixTimeMilliseconds()));
            Exec(c, "DELETE FROM transfer_files WHERE transferId = $id", ("$id", t.Id));
            using var cmd = c.CreateCommand();
            cmd.CommandText = """
                INSERT INTO transfer_files (id, transferId, relativePath, size, mime, localPath, state)
                VALUES ($id, $t, $rel, $size, $mime, $local, $state)
                """;
            var p = new[] { "$id", "$t", "$rel", "$size", "$mime", "$local", "$state" }.Select(n => cmd.Parameters.AddWithValue(n, DBNull.Value)).ToArray();
            p[1].Value = t.Id;
            foreach (var f in t.Files)
            {
                p[0].Value = f.Info.FileId;
                p[2].Value = f.Info.RelativePath;
                p[3].Value = f.Info.Size;
                p[4].Value = (object?)f.Info.Mime ?? DBNull.Value;
                p[5].Value = (object?)(t.Direction == TransferDirection.Incoming ? f.SavedPath : f.SourcePath) ?? DBNull.Value;
                p[6].Value = f.Done ? "Done" : "NotDone";
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
        Changed?.Invoke();
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<HistoryEntry> List()
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        // shortcut: loads the newest 1000 entries and filters in memory; page it if people keep years of history.
        cmd.CommandText = """
            SELECT t.id, t.deviceId, t.direction, t.state, t.totalBytes, t.errorCode, t.finishedAt,
                   (SELECT COUNT(*) FROM transfer_files f WHERE f.transferId = t.id),
                   (SELECT relativePath FROM transfer_files f WHERE f.transferId = t.id ORDER BY rowid LIMIT 1)
            FROM transfers t WHERE t.finishedAt IS NOT NULL ORDER BY t.finishedAt DESC LIMIT 1000
            """;
        using var r = cmd.ExecuteReader();
        var list = new List<HistoryEntry>();
        while (r.Read())
            list.Add(new HistoryEntry(r.GetString(0), r.GetString(1), Enum.Parse<TransferDirection>(r.GetString(2)),
                Enum.Parse<TransferState>(r.GetString(3)), r.GetInt64(4), r.IsDBNull(5) ? null : r.GetString(5),
                DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(6)), r.GetInt32(7), r.IsDBNull(8) ? "" : r.GetString(8)));
        return list;
    }

    public IReadOnlyList<HistoryFile> Files(string transferId)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT relativePath, size, localPath FROM transfer_files WHERE transferId = $id ORDER BY rowid";
        cmd.Parameters.AddWithValue("$id", transferId);
        using var r = cmd.ExecuteReader();
        var list = new List<HistoryFile>();
        while (r.Read()) list.Add(new HistoryFile(r.GetString(0), r.GetInt64(1), r.IsDBNull(2) ? null : r.GetString(2)));
        return list;
    }

    /// <summary>Removes the entry only; files on disk stay.</summary>
    public void Delete(string transferId) => Remove("WHERE id = $v", transferId);

    public void Clear() => Remove("", null);

    /// <summary>Drops entries older than <see cref="Keep"/>.</summary>
    public void Prune() => Remove("WHERE finishedAt < $v", (time.GetUtcNow() - Keep).ToUnixTimeMilliseconds());

    void Remove(string where, object? value)
    {
        int n;
        using (var c = db.Open())
        using (var tx = c.BeginTransaction())
        {
            (string, object)[] args = value == null ? [] : [("$v", value)];
            Exec(c, $"DELETE FROM transfer_files WHERE transferId IN (SELECT id FROM transfers {where})", args);
            n = Exec(c, $"DELETE FROM transfers {where}", args);
            tx.Commit();
        }
        if (n > 0) Changed?.Invoke();
    }

    static int Exec(SqliteConnection c, string sql, params (string, object)[] args)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v);
        return cmd.ExecuteNonQuery();
    }
}
