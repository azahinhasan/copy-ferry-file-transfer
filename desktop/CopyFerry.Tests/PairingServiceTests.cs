using CopyFerry.Core.Pairing;
using CopyFerry.Core.Security;
using CopyFerry.Core.Storage;
using Microsoft.Extensions.Time.Testing;

namespace CopyFerry.Tests;

public sealed class PairingServiceTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("cf-test-").FullName;
    readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    readonly DeviceStore _devices;
    readonly PairingService _pairing;

    public PairingServiceTests()
    {
        _devices = new DeviceStore(new Database(Path.Combine(_dir, "test.db")));
        _pairing = new PairingService(_devices, _time);
    }

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Token_works_once()
    {
        var t = _pairing.OpenWindow();
        Assert.NotNull(_pairing.Start(t.Token, "phone-1", "Pixel 9", "android"));
        Assert.Null(_pairing.Start(t.Token, "phone-1", "Pixel 9", "android"));
    }

    [Fact]
    public void Token_expires_after_120_seconds()
    {
        var t = _pairing.OpenWindow();
        _time.Advance(PairingService.TokenLifetime);
        Assert.False(_pairing.IsOpen);
        Assert.Null(_pairing.Start(t.Token, "phone-1", "Pixel 9", "android"));
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData("")]
    [InlineData(null)]
    public void Wrong_token_is_refused(string? token)
    {
        _pairing.OpenWindow();
        Assert.Null(_pairing.Start(token, "phone-1", "Pixel 9", "android"));
    }

    [Theory]
    [InlineData("../etc")]
    [InlineData("")]
    public void Bad_device_id_is_refused(string id) =>
        Assert.Null(_pairing.Start(_pairing.OpenWindow().Token, id, "Pixel 9", "android"));

    [Fact]
    public void Closed_window_refuses_the_old_token()
    {
        var t = _pairing.OpenWindow();
        _pairing.CloseWindow();
        Assert.Null(_pairing.Start(t.Token, "phone-1", "Pixel 9", "android"));
    }

    [Fact]
    public async Task Allow_stores_device_with_hashed_secret()
    {
        var r = _pairing.Start(_pairing.OpenWindow().Token, "phone-1", "Pixel 9", "android")!;
        var finish = _pairing.FinishAsync(r.Id);
        _pairing.Decide(r.Id, true);
        var secret = await finish;

        Assert.NotNull(secret);
        Assert.Equal(32, secret.Length);
        Assert.NotNull(_devices.Authenticate("phone-1", secret));
        Assert.Null(_devices.Authenticate("phone-1", Secrets.Random32()));
        Assert.Equal("Pixel 9", _devices.Get("phone-1")!.Name);
    }

    [Fact]
    public async Task Reject_stores_nothing()
    {
        var r = _pairing.Start(_pairing.OpenWindow().Token, "phone-1", "Pixel 9", "android")!;
        var finish = _pairing.FinishAsync(r.Id);
        _pairing.Decide(r.Id, false);

        Assert.Null(await finish);
        Assert.Empty(_devices.List());
    }

    [Fact]
    public async Task No_answer_in_60_seconds_rejects()
    {
        var r = _pairing.Start(_pairing.OpenWindow().Token, "phone-1", "Pixel 9", "android")!;
        var finish = _pairing.FinishAsync(r.Id);
        _time.Advance(PairingService.DecisionTimeout);

        Assert.Null(await finish.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(_devices.List());
        Assert.True(PairingService.WhenDecided(r).IsCompleted);
    }

    [Fact]
    public async Task Finish_only_counts_once()
    {
        var r = _pairing.Start(_pairing.OpenWindow().Token, "phone-1", "Pixel 9", "android")!;
        var first = _pairing.FinishAsync(r.Id);
        Assert.Null(await _pairing.FinishAsync(r.Id));
        _pairing.Decide(r.Id, true);
        Assert.NotNull(await first);
        Assert.Null(await _pairing.FinishAsync(r.Id));
    }

    [Fact]
    public void Name_is_trimmed_to_32_characters_without_control_characters()
    {
        var r = _pairing.Start(_pairing.OpenWindow().Token, "phone-1", "  A\u0007" + new string('b', 40), "android")!;
        Assert.Equal(32, r.Name.Length);
        Assert.StartsWith("Ab", r.Name);
    }
}
