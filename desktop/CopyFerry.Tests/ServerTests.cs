using CopyFerry.Core.Pairing;
using CopyFerry.Core.Protocol;
using CopyFerry.Core.Security;
using CopyFerry.Core.Storage;
using CopyFerry.Core.Transfers;
using CopyFerry.Server;
using CopyFerry.Server.Network;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace CopyFerry.Tests;

/// <summary>A test client playing the phone against the real Kestrel server over pinned TLS (SPEC section 19).</summary>
public sealed class ServerTests : IAsyncLifetime
{
    readonly string _dir = Directory.CreateTempSubdirectory("cf-test-").FullName;
    DeviceStore _devices = null!;
    PairingService _pairing = null!;
    ConnectionHub _hub = null!;
    TransferManager _transfers = null!;
    string _saveRoot = null!;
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
        _saveRoot = Path.Combine(_dir, "received");
        _transfers = new TransferManager(() => _saveRoot);
        _server = await CopyFerryServer.StartAsync(_cert, _pairing, _devices, _hub, _transfers, 0, IPAddress.Loopback);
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

    /// <summary>A phone that lost the PC's address asks the LAN; the PC answers its own id and stays silent for any other.</summary>
    [Fact]
    public async Task Discovery_answers_only_its_own_id()
    {
        using var discovery = Discovery.TryStart("pc-1", 0, IPAddress.Loopback)!;
        using var phone = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var pc = new IPEndPoint(IPAddress.Loopback, discovery.Port);
        await phone.SendAsync(Encoding.ASCII.GetBytes("COPYFERRY?someone-else"), pc);
        await phone.SendAsync(Encoding.ASCII.GetBytes("COPYFERRY?pc-1"), pc);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var answer = await phone.ReceiveAsync(timeout.Token);
        Assert.Equal("COPYFERRY!pc-1", Encoding.ASCII.GetString(answer.Buffer));
        Assert.Equal(0, phone.Available); // one answer only: the other id got none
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

    // ---- Files ----

    HttpClient Authed(string deviceId, string secret)
    {
        var http = Http();
        http.DefaultRequestHeaders.Add("X-Device-Id", deviceId);
        http.DefaultRequestHeaders.Authorization = new("Bearer", secret);
        return http;
    }

    static string Sha(byte[] b) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(b));

    static async Task Upload(HttpClient http, string transferId, params (string Id, string Path, byte[] Bytes)[] files)
    {
        var offer = new TransferOfferData(transferId, files.Select(f => new TransferFileInfo(f.Id, f.Path, f.Bytes.Length, null)).ToArray());
        (await http.PostAsJsonAsync("/v1/transfers", offer)).EnsureSuccessStatusCode();
        foreach (var f in files)
            Assert.Equal(HttpStatusCode.NoContent, (await http.PutAsync($"/v1/transfers/{transferId}/files/{f.Id}", new ByteArrayContent(f.Bytes))).StatusCode);
    }

    [Fact]
    public async Task Ask_every_time_waits_for_the_answer_and_rejects_with_403()
    {
        using var http = Authed("phone-1", await Pair());
        var offer = new TransferOfferData("t1", [new TransferFileInfo("f1", "a.txt", 1, null)]);
        var answer = new TaskCompletionSource<bool>();
        _transfers.Approve = (device, o) => { Assert.Equal("phone-1", device); return answer.Task; };

        var pending = http.PostAsJsonAsync("/v1/transfers", offer);
        await Task.Delay(200);
        Assert.False(pending.IsCompleted); // waits for the PC user
        answer.SetResult(false);
        var rejected = await pending;
        Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
        Assert.Contains("REJECTED", await rejected.Content.ReadAsStringAsync());
        Assert.Empty(_transfers.All);

        _transfers.Approve = (_, _) => Task.FromResult(true);
        (await http.PostAsJsonAsync("/v1/transfers", offer)).EnsureSuccessStatusCode();
        Assert.Single(_transfers.All);
    }

    [Fact]
    public async Task Phone_to_PC_upload_keeps_folders_and_verifies_hashes()
    {
        using var http = Authed("phone-1", await Pair());
        var big = new byte[3 * TransferManager.BufferSize + 17];
        Random.Shared.NextBytes(big);
        byte[] empty = [];
        await Upload(http, "t1", ("f1", "photos/beach.jpg", big), ("f2", "empty.txt", empty));

        var done = await http.PostAsJsonAsync("/v1/transfers/t1/complete",
            new TransferCompleteRequest([new FileHash("f1", Sha(big)), new FileHash("f2", Sha(empty))]));
        done.EnsureSuccessStatusCode();
        Assert.Equal(big, File.ReadAllBytes(Path.Combine(_saveRoot, "photos", "beach.jpg")));
        Assert.Empty(File.ReadAllBytes(Path.Combine(_saveRoot, "empty.txt")));
        Assert.Empty(Directory.GetFiles(_saveRoot, "*.part", SearchOption.AllDirectories));
        Assert.Equal(TransferState.Done, _transfers.All.Single().State);
    }

    [Fact]
    public async Task Hash_mismatch_fails_and_leaves_nothing()
    {
        using var http = Authed("phone-1", await Pair());
        await Upload(http, "t1", ("f1", "a.bin", [1, 2, 3]));
        var done = await http.PostAsJsonAsync("/v1/transfers/t1/complete", new TransferCompleteRequest([new FileHash("f1", Sha([9]))]));
        Assert.Equal(HttpStatusCode.Conflict, done.StatusCode);
        Assert.Equal("HASH_MISMATCH", (await done.Content.ReadFromJsonAsync<ApiError>())!.Code);
        Assert.Empty(Directory.GetFiles(_saveRoot, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Path_traversal_lands_inside_the_save_folder_and_names_are_kept_both()
    {
        using var http = Authed("phone-1", await Pair());
        Directory.CreateDirectory(_saveRoot);
        File.WriteAllText(Path.Combine(_saveRoot, "evil.txt"), "already here");
        await Upload(http, "t1", ("f1", "../../evil.txt", [1]), ("f2", "C:\\Windows\\CON.txt", [2]));
        (await http.PostAsJsonAsync("/v1/transfers/t1/complete",
            new TransferCompleteRequest([new FileHash("f1", Sha([1])), new FileHash("f2", Sha([2]))]))).EnsureSuccessStatusCode();

        Assert.Equal("already here", File.ReadAllText(Path.Combine(_saveRoot, "evil.txt")));
        Assert.Equal([1], File.ReadAllBytes(Path.Combine(_saveRoot, "evil (1).txt")));
        Assert.Equal([2], File.ReadAllBytes(Path.Combine(_saveRoot, "C", "Windows", "_CON.txt")));
        Assert.False(File.Exists(Path.Combine(_dir, "evil.txt")));
    }

    [Fact]
    public async Task Transfers_need_auth_and_belong_to_one_device()
    {
        using var one = Authed("phone-1", await Pair("phone-1"));
        using var two = Authed("phone-2", await Pair("phone-2"));
        await Upload(one, "t1", ("f1", "a.bin", [1]));

        Assert.Equal(HttpStatusCode.NotFound, (await two.PutAsync("/v1/transfers/t1/files/f1", new ByteArrayContent([1]))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await two.PostAsJsonAsync("/v1/transfers/t1/complete",
            new TransferCompleteRequest([new FileHash("f1", Sha([1]))]))).StatusCode);
        using var anon = Http();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/v1/transfers",
            new TransferOfferData("t2", [new TransferFileInfo("f1", "a", 1, null)]))).StatusCode);
    }

    [Fact]
    public async Task PC_to_phone_download_then_complete_marks_done()
    {
        using var http = Authed("phone-1", await Pair());
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "Holiday"));
        var bytes = new byte[TransferManager.BufferSize + 5];
        Random.Shared.NextBytes(bytes);
        File.WriteAllBytes(Path.Combine(folder.FullName, "day1.jpg"), bytes);

        var t = _transfers.CreateOutgoing("phone-1", [folder.FullName])!;
        var file = Assert.Single(t.Files);
        Assert.Equal("Holiday/day1.jpg", file.Info.RelativePath);

        var got = await http.GetByteArrayAsync($"/v1/transfers/{t.Id}/files/{file.Info.FileId}");
        Assert.Equal(bytes, got);
        (await http.PostAsJsonAsync($"/v1/transfers/{t.Id}/complete",
            new TransferCompleteRequest([new FileHash(file.Info.FileId, Sha(got))]))).EnsureSuccessStatusCode();
        Assert.Equal(TransferState.Done, t.State);

        using var other = Authed("phone-2", await Pair("phone-2"));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/v1/transfers/{t.Id}/files/{file.Info.FileId}")).StatusCode);
    }

    [Fact]
    public async Task Cancel_on_the_PC_removes_the_part_file()
    {
        using var http = Authed("phone-1", await Pair());
        var offer = new TransferOfferData("t1", [new TransferFileInfo("f1", "big.bin", 10_000_000, null)]);
        (await http.PostAsJsonAsync("/v1/transfers", offer)).EnsureSuccessStatusCode();
        var body = new System.IO.Pipelines.Pipe();
        var put = http.PutAsync("/v1/transfers/t1/files/f1", new StreamContent(body.Reader.AsStream()));
        await body.Writer.WriteAsync(new byte[100_000]);
        await body.Writer.FlushAsync();
        while (_transfers.All.Single().DoneBytes == 0) await Task.Delay(20);

        Assert.NotNull(_transfers.Cancel("t1"));
        await body.Writer.CompleteAsync(); // a real sender keeps writing and hits the reset; this one just stops
        try { await put; } catch (HttpRequestException) { } // the server may reset the stream
        Assert.Equal(TransferState.Cancelled, _transfers.All.Single().State);
        Assert.Empty(Directory.GetFiles(_saveRoot, "*", SearchOption.AllDirectories));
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
            await using var s = await CopyFerryServer.StartAsync(_cert, _pairing, _devices, _hub, _transfers, busy, IPAddress.Loopback);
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
