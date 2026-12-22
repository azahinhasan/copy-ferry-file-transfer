using CopyFerry.Core.Security;
using Microsoft.Data.Sqlite;

namespace CopyFerry.Core.Storage;

public sealed record Device(string Id, string Name, string Platform, DateTimeOffset PairedAt, DateTimeOffset? LastSeenAt);

/// <summary>Paired devices. The PC keeps only a hash of each device secret (SPEC section 7).</summary>
public sealed class DeviceStore(Database db)
{
    /// <summary>Raised after any add, delete or rename.</summary>
    public event Action? Changed;

    public void Add(string id, string name, string platform, byte[] secret)
    {
        using (var c = db.Open())
        {
            Exec(c, """
                INSERT INTO devices (id, name, platform, secret, pairedAt) VALUES ($id, $name, $platform, $secret, $now)
                ON CONFLICT(id) DO UPDATE SET name = $name, platform = $platform, secret = $secret, pairedAt = $now
                """, ("$id", id), ("$name", name), ("$platform", platform), ("$secret", Secrets.Hash(secret)),
                ("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        }
        Changed?.Invoke();
    }

    public IReadOnlyList<Device> List()
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id, name, platform, pairedAt, lastSeenAt FROM devices ORDER BY pairedAt";
        using var r = cmd.ExecuteReader();
        var list = new List<Device>();
        while (r.Read())
            list.Add(new Device(r.GetString(0), r.GetString(1), r.GetString(2),
                DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(3)),
                r.IsDBNull(4) ? null : DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(4))));
        return list;
    }

    public Device? Get(string id) => List().FirstOrDefault(d => d.Id == id);

    /// <summary>The device if <paramref name="secret"/> matches its stored hash, else null.</summary>
    public Device? Authenticate(string id, byte[] secret)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT secret FROM devices WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteScalar() is string hash && Secrets.HashMatches(hash, secret) ? Get(id) : null;
    }

    public void TouchLastSeen(string id)
    {
        using var c = db.Open();
        Exec(c, "UPDATE devices SET lastSeenAt = $now WHERE id = $id",
            ("$id", id), ("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
    }

    public bool Delete(string id)
    {
        int n;
        using (var c = db.Open()) n = Exec(c, "DELETE FROM devices WHERE id = $id", ("$id", id));
        if (n > 0) Changed?.Invoke();
        return n > 0;
    }

    static int Exec(SqliteConnection c, string sql, params (string, object)[] args)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v);
        return cmd.ExecuteNonQuery();
    }
}
