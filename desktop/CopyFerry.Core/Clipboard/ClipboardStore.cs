using CopyFerry.Core.Storage;

namespace CopyFerry.Core.Clipboard;

/// <summary>The clipboard_items table (SPEC section 15) plus the redesign's pinned flag.</summary>
public sealed class ClipboardStore(Database db)
{
    public IReadOnlyList<ClipboardItem> Load()
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id, text, direction, createdAt, pinned, deviceId FROM clipboard_items ORDER BY createdAt DESC";
        using var r = cmd.ExecuteReader();
        var list = new List<ClipboardItem>();
        while (r.Read())
            list.Add(new ClipboardItem(r.GetString(0), r.GetString(1), r.GetString(2) == "incoming",
                DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(3)).ToLocalTime(), r.GetInt64(4) != 0, r.IsDBNull(5) ? null : r.GetString(5)));
        return list;
    }

    public void Save(ClipboardItem i) => Exec("""
        INSERT INTO clipboard_items (id, deviceId, direction, text, hash, createdAt, pinned) VALUES ($id, $dev, $d, $t, $h, $at, $p)
        ON CONFLICT(id) DO UPDATE SET pinned = $p, createdAt = $at
        """, ("$id", i.Id), ("$dev", (object?)i.DeviceId ?? DBNull.Value), ("$d", i.FromPhone ? "incoming" : "outgoing"), ("$t", i.Text), ("$h", ClipboardService.Hash(i.Text)),
        ("$at", i.At.ToUnixTimeMilliseconds()), ("$p", i.Pinned ? 1 : 0));

    public void Delete(string id) => Exec("DELETE FROM clipboard_items WHERE id = $id", ("$id", id));

    /// <summary>Removes unpinned clips older than <paramref name="before"/>; pinned clips have no time limit.</summary>
    public void Prune(DateTimeOffset before) => Exec("DELETE FROM clipboard_items WHERE pinned = 0 AND createdAt < $b", ("$b", before.ToUnixTimeMilliseconds()));

    void Exec(string sql, params (string Name, object Value)[] args)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v);
        cmd.ExecuteNonQuery();
    }
}
