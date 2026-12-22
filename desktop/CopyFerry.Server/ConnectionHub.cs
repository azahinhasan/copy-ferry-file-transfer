using CopyFerry.Core.Protocol;
using CopyFerry.Core.Storage;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;

namespace CopyFerry.Server;

/// <summary>One control WebSocket per paired phone (SPEC sections 5, 6 and 8).</summary>
public sealed class ConnectionHub(DeviceStore devices, string pcId, Func<string> pcName, string appVersion)
{
    public static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(15);
    /// <summary>Two missed pings plus a little slack.</summary>
    public static TimeSpan DeadAfter => PingInterval * 2 + TimeSpan.FromSeconds(5);
    public const int MaxMessageBytes = 2 * 1024 * 1024; // 1 MB clipboard text plus JSON overhead

    sealed class Connection(WebSocket ws, CancellationToken outer)
    {
        public WebSocket Ws { get; } = ws;
        public CancellationTokenSource Cts { get; } = CancellationTokenSource.CreateLinkedTokenSource(outer);
        public SemaphoreSlim SendLock { get; } = new(1, 1);
        public long LastReceivedTicks = Environment.TickCount64;
    }

    readonly ConcurrentDictionary<string, Connection> _conns = new();

    public string PcId => pcId;
    public string PcName => pcName();

    /// <summary>A device connected or disconnected. Raised on a server thread.</summary>
    public event Action? Changed;

    /// <summary>Messages the hub does not handle itself (clipboard, transfers in later milestones).</summary>
    public event Action<string, Envelope>? MessageReceived;

    public bool IsConnected(string deviceId) => _conns.ContainsKey(deviceId);

    public async Task<bool> SendAsync(string deviceId, Envelope message)
    {
        return _conns.TryGetValue(deviceId, out var c) && await SendAsync(c, message);
    }

    /// <summary>Deletes the device and drops its connection at once (SPEC section 7).</summary>
    public async Task UnpairAsync(string deviceId)
    {
        devices.Delete(deviceId);
        if (!_conns.TryGetValue(deviceId, out var c)) return;
        await SendAsync(c, Envelope.Create(MessageTypes.DeviceUnpair));
        await CloseAsync(c, WebSocketCloseStatus.NormalClosure, "UNPAIRED");
    }

    internal async Task RunAsync(WebSocket ws, Device device, CancellationToken aborted)
    {
        var conn = new Connection(ws, aborted);
        if (_conns.TryGetValue(device.Id, out var old)) old.Cts.Cancel(); // newest connection wins
        _conns[device.Id] = conn;
        devices.TouchLastSeen(device.Id);
        Changed?.Invoke();

        var pinger = PingLoopAsync(conn);
        try
        {
            await SendAsync(conn, Envelope.Create(MessageTypes.Hello,
                new HelloData(PcId, PcName, appVersion, Envelope.ProtocolVersion, ["files", "clipboard"])));
            await ReceiveLoopAsync(conn, device);
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
        finally
        {
            conn.Cts.Cancel();
            await pinger;
            _conns.TryRemove(new KeyValuePair<string, Connection>(device.Id, conn));
            devices.TouchLastSeen(device.Id);
            Changed?.Invoke();
        }
    }

    async Task ReceiveLoopAsync(Connection c, Device device)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (c.Ws.State == WebSocketState.Open)
        {
            message.SetLength(0);
            WebSocketReceiveResult r;
            do
            {
                r = await c.Ws.ReceiveAsync(buffer, c.Cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) return;
                message.Write(buffer, 0, r.Count);
                if (message.Length > MaxMessageBytes)
                {
                    await CloseAsync(c, WebSocketCloseStatus.MessageTooBig, "TOO_BIG");
                    return;
                }
            } while (!r.EndOfMessage);
            Interlocked.Exchange(ref c.LastReceivedTicks, Environment.TickCount64);

            Envelope e;
            try { e = Envelope.Parse(message.GetBuffer().AsSpan(0, (int)message.Length)); }
            catch (JsonException)
            {
                await CloseAsync(c, WebSocketCloseStatus.InvalidPayloadData, "BAD_MESSAGE");
                return;
            }

            switch (e.Type)
            {
                case MessageTypes.Ping:
                    await SendAsync(c, Envelope.Create(MessageTypes.Pong));
                    break;
                case MessageTypes.Pong:
                    break;
                case MessageTypes.Hello:
                    if (!TryReadHello(e, out var hello) || hello.Protocol != Envelope.ProtocolVersion)
                    {
                        await CloseAsync(c, WebSocketCloseStatus.PolicyViolation, "UPDATE_REQUIRED");
                        return;
                    }
                    break;
                case MessageTypes.DeviceUnpair:
                    devices.Delete(device.Id);
                    await CloseAsync(c, WebSocketCloseStatus.NormalClosure, "UNPAIRED");
                    return;
                default:
                    MessageReceived?.Invoke(device.Id, e);
                    break;
            }
        }
    }

    async Task PingLoopAsync(Connection c)
    {
        try
        {
            while (true)
            {
                await Task.Delay(PingInterval, c.Cts.Token);
                if (Environment.TickCount64 - Interlocked.Read(ref c.LastReceivedTicks) > DeadAfter.TotalMilliseconds)
                {
                    c.Cts.Cancel(); // dead: aborts the receive loop
                    return;
                }
                await SendAsync(c, Envelope.Create(MessageTypes.Ping));
            }
        }
        catch (OperationCanceledException) { }
    }

    static bool TryReadHello(Envelope e, out HelloData hello)
    {
        try { hello = e.DataAs<HelloData>(); return true; }
        catch (JsonException) { hello = null!; return false; }
    }

    static async Task<bool> SendAsync(Connection c, Envelope message)
    {
        try
        {
            await c.SendLock.WaitAsync(c.Cts.Token);
            try { await c.Ws.SendAsync(message.ToUtf8(), WebSocketMessageType.Text, true, c.Cts.Token); }
            finally { c.SendLock.Release(); }
            return true;
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException or ObjectDisposedException) { return false; }
    }

    static async Task CloseAsync(Connection c, WebSocketCloseStatus status, string reason)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await c.Ws.CloseOutputAsync(status, reason, timeout.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException or ObjectDisposedException) { }
        // Let the receive loop read the peer's close reply; aborting at once can reset the socket and lose our close frame.
        c.Cts.CancelAfter(TimeSpan.FromSeconds(2));
    }
}
