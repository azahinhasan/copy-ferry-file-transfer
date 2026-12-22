using CopyFerry.Core.Clipboard;
using CopyFerry.Core.Protocol;
using CopyFerry.Core.Storage;
using CopyFerry.Core.Transfers;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace CopyFerry.Tests;

/// <summary>Behaviour added by the redesign: pinned clips, the v2 migration, Accept files: Ask, Forget.</summary>
public sealed class RedesignTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("cf-test-").FullName;
    readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    string DbPath => Path.Combine(_dir, "test.db");

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Clips_persist_and_pinned_ones_outlive_the_time_limit()
    {
        var db = new Database(DbPath);
        var c = new ClipboardService(_time, new ClipboardStore(db));
        c.OnLocalCopy("keep me");
        c.OnLocalCopy("let me go");
        c.Pin(c.Items.Single(i => i.Text == "keep me").Id, true);

        _time.Advance(ClipboardService.KeepFor + TimeSpan.FromMinutes(1));
        Assert.Equal(["keep me"], c.Items.Select(i => i.Text));

        // A restart reads the same clips back from the database.
        var again = new ClipboardService(_time, new ClipboardStore(new Database(DbPath)));
        var item = Assert.Single(again.Items);
        Assert.Equal("keep me", item.Text);
        Assert.True(item.Pinned);
    }

    [Fact]
    public void Deleted_clips_stay_deleted_after_a_restart()
    {
        var c = new ClipboardService(_time, new ClipboardStore(new Database(DbPath)));
        c.OnLocalCopy("secret");
        c.Delete(c.Items[0].Id);
        Assert.Empty(new ClipboardService(_time, new ClipboardStore(new Database(DbPath))).Items);
    }

    [Fact]
    public void Migration_adds_pinned_and_keeps_existing_rows()
    {
        // A database from before the redesign: clipboard_items without pinned, plus a setting.
        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DbPath, Pooling = false }.ToString()))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE clipboard_items (id TEXT PRIMARY KEY, deviceId TEXT, direction TEXT NOT NULL, text TEXT NOT NULL,
                    hash TEXT NOT NULL, createdAt INTEGER NOT NULL);
                CREATE TABLE settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
                INSERT INTO settings VALUES ('theme', 'dark');
                """;
            cmd.ExecuteNonQuery();
            cmd.CommandText = "INSERT INTO clipboard_items VALUES ('a', NULL, 'incoming', 'old clip', 'h', $t)";
            cmd.Parameters.AddWithValue("$t", _time.GetUtcNow().ToUnixTimeMilliseconds());
            cmd.ExecuteNonQuery();
        }

        var db = new Database(DbPath);
        Assert.Equal("dark", new SettingsStore(db).Get("theme"));
        var item = Assert.Single(new ClipboardStore(db).Load());
        Assert.Equal("old clip", item.Text);
        Assert.True(item.FromPhone);
        Assert.False(item.Pinned);
        _ = new Database(DbPath); // running the migration twice is harmless
    }

    static TransferOfferData Offer() => new("t1", [new TransferFileInfo("f1", "a.txt", 3, null)]);

    [Fact]
    public async Task Ask_accepts_rejects_and_counts_silence_as_no()
    {
        var m = new TransferManager(() => _dir);
        Assert.True(await m.ApproveAsync("phone", Offer())); // Always: no question

        m.Approve = (_, _) => Task.FromResult(false);
        Assert.False(await m.ApproveAsync("phone", Offer()));

        m.Approve = (_, _) => Task.FromResult(true);
        Assert.True(await m.ApproveAsync("phone", Offer()));

        var never = new TaskCompletionSource<bool>();
        m.Approve = (_, _) => never.Task;
        m.ApproveTimeout = TimeSpan.FromMilliseconds(50);
        Assert.False(await m.ApproveAsync("phone", Offer()));
    }

    [Fact]
    public void Forget_removes_finished_transfers_only()
    {
        var m = new TransferManager(() => _dir);
        var file = Path.Combine(_dir, "a.txt");
        File.WriteAllText(file, "abc");
        var t = m.CreateOutgoing("phone", [file])!;
        m.Forget(t.Id);
        Assert.Single(m.All); // still waiting: kept

        m.Cancel(t.Id);
        m.Forget(t.Id);
        Assert.Empty(m.All);
    }
}
