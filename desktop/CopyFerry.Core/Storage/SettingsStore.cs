namespace CopyFerry.Core.Storage;

/// <summary>Key/value settings (SPEC section 14). Typed accessors are added as settings get built.</summary>
public sealed class SettingsStore(Database db)
{
    public const int DefaultPort = 47820;

    public string? Get(string key)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE key = $k";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void Set(string key, string value)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO settings (key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = $v";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }

    /// <summary>This PC's stable id, created on first use.</summary>
    public string PcId => Get("pcId") ?? Create("pcId", Guid.NewGuid().ToString());

    public string DeviceName => Get("deviceName") ?? Environment.MachineName;

    public int Port => int.TryParse(Get("port"), out var p) && p is >= 1024 and <= 65535 ? p : DefaultPort;

    string Create(string key, string value)
    {
        Set(key, value);
        return value;
    }
}
