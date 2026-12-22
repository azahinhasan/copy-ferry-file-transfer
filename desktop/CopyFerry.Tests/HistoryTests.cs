using CopyFerry.Core.Protocol;
using CopyFerry.Core.Storage;
using CopyFerry.Core.Transfers;
using Microsoft.Extensions.Time.Testing;
using System.Security.Cryptography;
using System.Text;

namespace CopyFerry.Tests;

public sealed class HistoryTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("cf-test-").FullName;
    readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    readonly HistoryStore _history;
    readonly TransferManager _transfers;

    public HistoryTests()
    {
        _history = new HistoryStore(new Database(Path.Combine(_dir, "test.db")), _time);
        _transfers = new TransferManager(() => Path.Combine(_dir, "save"));
        _transfers.Finished += _history.Record;
    }

    public void Dispose() => Directory.Delete(_dir, true);

    string MakeFolder()
    {
        var src = Path.Combine(_dir, "album");
        Directory.CreateDirectory(Path.Combine(src, "sub"));
        File.WriteAllText(Path.Combine(src, "a.txt"), "aaa");
        File.WriteAllText(Path.Combine(src, "sub", "b.txt"), "bb");
        return src;
    }

    [Fact]
    public void A_finished_send_is_recorded_with_its_source_files_and_can_be_sent_again()
    {
        var t = _transfers.CreateOutgoing("phone-1", [MakeFolder()])!;
        _transfers.Cancel(t.Id);

        var e = Assert.Single(_history.List());
        Assert.Equal((TransferDirection.Outgoing, TransferState.Cancelled, 2, 5L), (e.Direction, e.State, e.FileCount, e.TotalBytes));
        var files = _history.Files(t.Id);
        Assert.All(files, f => Assert.True(File.Exists(f.LocalPath)));

        // Send again keeps the folder structure on the phone.
        var again = _transfers.CreateOutgoing("phone-1", files.Select(f => (f.LocalPath!, f.RelativePath)))!;
        Assert.Equal(t.Files.Select(f => f.Info.RelativePath).Order(), again.Files.Select(f => f.Info.RelativePath).Order());
        Assert.Contains("album/sub/b.txt", again.Files.Select(f => f.Info.RelativePath));
    }

    [Fact]
    public async Task A_received_file_is_recorded_with_where_it_was_saved()
    {
        var bytes = Encoding.UTF8.GetBytes("hello");
        Assert.Null(_transfers.OfferIncoming("phone-1", new TransferOfferData("t1", [new TransferFileInfo("f1", "note.txt", bytes.Length, "text/plain")])));
        Assert.Null(await _transfers.ReceiveFileAsync("phone-1", "t1", "f1", new MemoryStream(bytes), default));
        Assert.Null(_transfers.Complete("phone-1", "t1", [new FileHash("f1", Convert.ToHexStringLower(SHA256.HashData(bytes)))]));

        var e = Assert.Single(_history.List());
        Assert.Equal((TransferDirection.Incoming, TransferState.Done, "note.txt"), (e.Direction, e.State, e.FirstPath));
        Assert.Equal(Path.Combine(_dir, "save", "note.txt"), Assert.Single(_history.Files("t1")).LocalPath);
    }

    [Fact]
    public void Failures_keep_their_error_code()
    {
        var t = _transfers.CreateOutgoing("phone-1", [MakeFolder()])!;
        _transfers.DeviceOffline("phone-1");
        Assert.Equal("CONNECTION_LOST", Assert.Single(_history.List()).ErrorCode);
        Assert.Equal(TransferState.Failed, _history.List()[0].State);
        Assert.NotNull(t);
    }

    [Fact]
    public void Delete_clear_and_prune()
    {
        var src = MakeFolder();
        var old = _transfers.CreateOutgoing("phone-1", [src])!;
        _transfers.Cancel(old.Id);
        _time.Advance(TimeSpan.FromDays(31));
        var recent = _transfers.CreateOutgoing("phone-1", [src])!;
        _transfers.Cancel(recent.Id);

        _history.Prune();
        Assert.Equal(recent.Id, Assert.Single(_history.List()).Id);
        Assert.Empty(_history.Files(old.Id));

        _history.Delete(recent.Id);
        Assert.Empty(_history.List());
        Assert.True(File.Exists(Path.Combine(src, "a.txt"))); // removing history never deletes files

        var third = _transfers.CreateOutgoing("phone-1", [src])!;
        _transfers.Cancel(third.Id);
        _history.Clear();
        Assert.Empty(_history.List());
    }
}
