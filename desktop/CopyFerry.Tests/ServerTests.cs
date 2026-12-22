using CopyFerry.Core.Pairing;
using CopyFerry.Core.Protocol;
using CopyFerry.Core.Security;
using CopyFerry.Core.Storage;
using CopyFerry.Server;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;

namespace CopyFerry.Tests;

/// <summary>A test client playing the phone against the real Kestrel server over pinned TLS (SPEC section 19).</summary>
public sealed class ServerTests : IAsyncLifetime
{
    readonly string _dir = Directory.CreateTempSubdirectory("cf-test-").FullName;
    DeviceStore _devices = null!;
    PairingService _pairing = null!;
    ConnectionHub _hub = null!;
    CopyFerryServer _server = null!;
    X509Certificate2 _cert = null!;
    string _fp = null!;

    public async Task InitializeAsync()
    {
        _cert = CertificateStore.LoadOrCreate(Path.Combine(_dir, "cert.bin"));
        _fp = CertificateStore.Fingerprint(_cert);
        _devices = new DeviceStore(new Database(Path.Combine(_dir, "test.db")));
        _pairing = new PairingService(_devices, TimeProvider.System);
        _hub = new ConnectionHub(_devices, "pc-1", () => "Office PC", "0.1.0");
        _server = await CopyFerryServer.StartAsync(_cert, _pairing, _devices, _hub, 0, IPAddress.Loopback);
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        _cert.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { } // SQLite WAL may hold the file briefly
    }

    Uri Base => new($"https://127.0.0.1:{_server.Port}");

    /// <summary>Accepts only the pinned certificate, like the phone does.</summary>
    HttpClient Http() => new(new SocketsHttpHandler
    {
        SslOptions = { RemoteCertificateValidationCallback = (_, c, _, _) => c != null && Pin(c) },
    }) { BaseAddress = Base };

    bool Pin(X509Certificate c) => CertificateStore.Fingerprint(new X509Certificate2(c)) == _fp;

    async Task<ClientWebSocket> Connect(string deviceId, string secret)
    {
        var ws = new ClientWebSocket();
        ws.Options.RemoteCertificateValidationCallback = (_, c, _, _) => c != null && Pin(c);
        ws.Options.SetRequestHeader("X-Device-Id", deviceId);
        ws.Options.SetRequestHeader("Authorization", "Bearer " + secret);
        ws.Options.CollectHttpResponseDetails = true;
        await ws.ConnectAsync(new Uri($"wss://127.0.0.1:{_server.Port}/v1/ws"), CancellationToken.None);
        return ws;
    }

    static async Task<Envelope> Receive(ClientWebSocket ws)
    {
        var buf = new byte[64 * 1024];
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var r = await ws.ReceiveAsync(buf, cts.Token);
        Assert.Equal(WebSocketMessageType.Text, r.MessageType);
        return Envelope.Parse(buf.AsSpan(0, r.Count));
    }

    static Task Send(ClientWebSocket ws, Envelope e) => ws.SendAsync(e.ToUtf8(), WebSocketMessageType.Text, true, CancellationToken.None);

    /// <summary>QR pairing as the phone does it, with the PC user clicking Allow.</summary>
    async Task<string> Pair(string deviceId = "phone-1")
    {
        var ticket = _pairing.OpenWindow();
        _pairing.Requested += r => _pairing.Decide(r.Id, true);
        using var http = Http();
        var start = await http.PostAsJsonAsync("/v1/pair/start", new PairStartRequest(ticket.Token, deviceId, "Pixel 9", "android"));
        start.EnsureSuccessStatusCode();
        var id = (await start.Content.ReadFromJsonAsync<PairStartResponse>())!.PairingId;
        var finish = await http.PostAsJsonAsync("/v1/pair/finish", new PairFinishRequest(id));
        finish.EnsureSuccessStatusCode();
        var body = (await finish.Content.ReadFromJsonAsync<PairFinishResponse>())!;
        Assert.Equal("pc-1", body.PcId);
        return body.Secret;
    }

    [Fact]
    public async Task Qr_pairing_then_websocket_hello_and_ping()
    {
        var secret = await Pair();
        using var ws = await Connect("phone-1", secret);

        var hello = await Receive(ws);
        Assert.Equal(MessageTypes.Hello, hello.Type);
        Assert.Equal("Office PC", hello.DataAs<HelloData>().Name);
        Assert.True(_hub.IsConnected("phone-1"));

        await Send(ws, Envelope.Create(MessageTypes.Hello, new HelloData("phone-1", "Pixel 9", "0.1.0", 1, [])));
        await Send(ws, Envelope.Create(MessageTypes.Ping));
        Assert.Equal(MessageTypes.Pong, (await Receive(ws)).Type);
    }

    [Fact]
    public async Task Wrong_secret_is_refused()
    {
        await Pair();
        var e = await Assert.ThrowsAsync<WebSocketException>(() => Connect("phone-1", Secrets.ToBase64Url(Secrets.Random32())));
        Assert.False(_hub.IsConnected("phone-1"));
    }

    [Fact]
    public async Task Unknown_device_is_refused_with_401()
    {
        using var ws = new ClientWebSocket();
        ws.Options.RemoteCertificateValidationCallback = (_, c, _, _) => c != null && Pin(c);
        ws.Options.CollectHttpResponseDetails = true;
        await Assert.ThrowsAsync<WebSocketException>(() => ws.ConnectAsync(new Uri($"wss://127.0.0.1:{_server.Port}/v1/ws"), CancellationToken.None));
        Assert.Equal(HttpStatusCode.Unauthorized, ws.HttpStatusCode);
    }

    [Fact]
    public async Task Used_or_wrong_token_returns_TOKEN_INVALID()
    {
        var ticket = _pairing.OpenWindow();
        using var http = Http();
        var ok = await http.PostAsJsonAsync("/v1/pair/start", new PairStartRequest(ticket.Token, "phone-1", "Pixel 9", "android"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        var again = await http.PostAsJsonAsync("/v1/pair/start", new PairStartRequest(ticket.Token, "phone-2", "Other", "android"));
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
        Assert.Equal("TOKEN_INVALID", (await again.Content.ReadFromJsonAsync<ApiError>())!.Code);
    }

    [Fact]
    public async Task Rejected_pairing_returns_403_and_stores_nothing()
    {
        var ticket = _pairing.OpenWindow();
        _pairing.Requested += r => _pairing.Decide(r.Id, false);
        using var http = Http();
        var start = await http.PostAsJsonAsync("/v1/pair/start", new PairStartRequest(ticket.Token, "phone-1", "Pixel 9", "android"));
        var id = (await start.Content.ReadFromJsonAsync<PairStartResponse>())!.PairingId;
        var finish = await http.PostAsJsonAsync("/v1/pair/finish", new PairFinishRequest(id));
        Assert.Equal(HttpStatusCode.Forbidden, finish.StatusCode);
        Assert.Empty(_devices.List());
    }

    /// <summary>Accepts any certificate and remembers it, like the phone's first manual-pairing request.</summary>
    static HttpClient CapturingHttp(Uri baseAddress, Action<string> seen) => new(new SocketsHttpHandler
    {
        SslOptions = { RemoteCertificateValidationCallback = (_, c, _, _) => { seen(CertificateStore.Fingerprint(new X509Certificate2(c!))); return true; } },
    }) { BaseAddress = baseAddress };

    [Fact]
    public async Task Manual_pairing_both_sides_show_the_same_code()
    {
        _pairing.OpenWindow();
        string? pcCode = null;
        _pairing.Requested += r => { pcCode = r.Code; _pairing.Decide(r.Id, true); };
        string seenFp = "";
        using var http = CapturingHttp(Base, fp => seenFp = fp);

        var start = await http.PostAsJsonAsync("/v1/pair/manual/start", new ManualStartRequest("phone-1", "Pixel 9", "android"));
        start.EnsureSuccessStatusCode();
        var s = (await start.Content.ReadFromJsonAsync<ManualStartResponse>())!;
        Assert.Null(pcCode); // the PC asks only once the code exists

        var phoneNonce = Secrets.Random32();
        var reveal = await http.PostAsJsonAsync("/v1/pair/manual/reveal", new ManualRevealRequest(s.PairingId, Secrets.ToBase64Url(phoneNonce)));
        reveal.EnsureSuccessStatusCode();
        var pcNonce = Secrets.FromBase64Url((await reveal.Content.ReadFromJsonAsync<ManualRevealResponse>())!.PcNonce)!;

        Assert.Equal(s.Commitment, PairingCode.Commitment(pcNonce));
        Assert.Equal(_fp, seenFp);
        Assert.Equal(pcCode, PairingCode.Compute(Convert.FromHexString(seenFp), pcNonce, phoneNonce));

        // A second reveal must not hand out a new code.
        var again = await http.PostAsJsonAsync("/v1/pair/manual/reveal", new ManualRevealRequest(s.PairingId, Secrets.ToBase64Url(Secrets.Random32())));
        Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);

        var finish = await http.PostAsJsonAsync("/v1/pair/finish", new PairFinishRequest(s.PairingId));
        finish.EnsureSuccessStatusCode();
        Assert.Single(_devices.List());
    }

    [Fact]
    public async Task Manual_pairing_needs_the_open_window_and_uses_it_up()
    {
        using var http = Http();
        var closed = await http.PostAsJsonAsync("/v1/pair/manual/start", new ManualStartRequest("phone-1", "Pixel 9", "android"));
        Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
        Assert.Equal("PAIRING_CLOSED", (await closed.Content.ReadFromJsonAsync<ApiError>())!.Code);

        var ticket = _pairing.OpenWindow();
        (await http.PostAsJsonAsync("/v1/pair/manual/start", new ManualStartRequest("phone-1", "Pixel 9", "android"))).EnsureSuccessStatusCode();
        var qr = await http.PostAsJsonAsync("/v1/pair/start", new PairStartRequest(ticket.Token, "phone-2", "Other", "android"));
        Assert.Equal(HttpStatusCode.Unauthorized, qr.StatusCode);
    }

    [Fact]
    public async Task Manual_finish_before_reveal_and_phone_cancel_store_nothing()
    {
        _pairing.OpenWindow();
        var asked = new TaskCompletionSource<PairingRequest>();
        _pairing.Requested += r => asked.TrySetResult(r);
        using var http = Http();
        var s = (await (await http.PostAsJsonAsync("/v1/pair/manual/start", new ManualStartRequest("phone-1", "Pixel 9", "android")))
            .Content.ReadFromJsonAsync<ManualStartResponse>())!;

        var early = await http.PostAsJsonAsync("/v1/pair/finish", new PairFinishRequest(s.PairingId));
        Assert.Equal(HttpStatusCode.Forbidden, early.StatusCode);

        _pairing.OpenWindow();
        s = (await (await http.PostAsJsonAsync("/v1/pair/manual/start", new ManualStartRequest("phone-1", "Pixel 9", "android")))
            .Content.ReadFromJsonAsync<ManualStartResponse>())!;
        (await http.PostAsJsonAsync("/v1/pair/manual/reveal", new ManualRevealRequest(s.PairingId, Secrets.ToBase64Url(Secrets.Random32())))).EnsureSuccessStatusCode();
        var r = await asked.Task;
        (await http.PostAsJsonAsync("/v1/pair/cancel", new PairFinishRequest(s.PairingId))).EnsureSuccessStatusCode();
        await PairingService.WhenDecided(r).WaitAsync(TimeSpan.FromSeconds(5)); // the PC dialog closes
        var finish = await http.PostAsJsonAsync("/v1/pair/finish", new PairFinishRequest(s.PairingId));
        Assert.Equal(HttpStatusCode.Forbidden, finish.StatusCode);
        Assert.Empty(_devices.List());
    }

    [Fact]
    public async Task Pair_start_is_rate_limited_to_5_per_minute()
    {
        using var http = Http();
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
            codes.Add((await http.PostAsJsonAsync("/v1/pair/start", new PairStartRequest("nope", "phone-1", "x", "android"))).StatusCode);
        Assert.All(codes.Take(5), c => Assert.Equal(HttpStatusCode.Unauthorized, c));
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[5]);
    }

    [Fact]
    public async Task Unpair_closes_the_connection_at_once_and_refuses_reconnect()
    {
        var secret = await Pair();
        using var ws = await Connect("phone-1", secret);
        await Receive(ws); // hello

        await _hub.UnpairAsync("phone-1");
        Assert.Equal(MessageTypes.DeviceUnpair, (await Receive(ws)).Type);

        var buf = new byte[1024];
        var close = await ws.ReceiveAsync(buf, new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token);
        Assert.Equal(WebSocketMessageType.Close, close.MessageType);
        await Assert.ThrowsAsync<WebSocketException>(() => Connect("phone-1", secret));
    }

    [Fact]
    public async Task Protocol_major_mismatch_closes_with_UPDATE_REQUIRED()
    {
        var secret = await Pair();
        using var ws = await Connect("phone-1", secret);
        await Receive(ws); // hello
        await Send(ws, Envelope.Create(MessageTypes.Hello, new HelloData("phone-1", "Pixel 9", "9.0.0", 2, [])));

        var close = await ws.ReceiveAsync(new byte[1024], new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token);
        Assert.Equal(WebSocketMessageType.Close, close.MessageType);
        Assert.Equal("UPDATE_REQUIRED", ws.CloseStatusDescription);
    }

    [Fact]
    public async Task Reconnect_after_drop_works()
    {
        var secret = await Pair();
        using (var ws = await Connect("phone-1", secret))
        {
            await Receive(ws);
            ws.Abort(); // like Wi-Fi going away
        }
        using var again = await Connect("phone-1", secret);
        Assert.Equal(MessageTypes.Hello, (await Receive(again)).Type);
    }

    [Fact]
    public async Task Busy_port_falls_back_to_the_next_one()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var busy = ((IPEndPoint)listener.LocalEndpoint).Port;
        try
        {
            await using var s = await CopyFerryServer.StartAsync(_cert, _pairing, _devices, _hub, busy, IPAddress.Loopback);
            Assert.InRange(s.Port, busy + 1, busy + CopyFerryServer.PortAttempts - 1);
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public void Certificate_is_kept_between_runs()
    {
        using var again = CertificateStore.LoadOrCreate(Path.Combine(_dir, "cert.bin"));
        Assert.Equal(_fp, CertificateStore.Fingerprint(again));
        Assert.True(again.HasPrivateKey);
    }
}
