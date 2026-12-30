using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace CopyFerry.Server.Network;

/// <summary>
/// Lets a paired phone find this PC again after the router gives it a new address (docs/PROTOCOL.md, Discovery).
/// Answers "where is PC &lt;id&gt;?" on UDP, only for this PC's own id, and announces itself when it starts, when its
/// address changes and on <see cref="Announce"/>. The answer is only a hint where to dial: the phone still checks
/// the pinned certificate and sends its secret.
/// </summary>
public sealed class Discovery : IDisposable
{
    /// <summary>Where phones listen for announcements.</summary>
    public const int PhonePort = 47820;

    readonly UdpClient _udp;
    readonly byte[] _ask, _here;
    readonly CancellationTokenSource _cts = new();

    Discovery(UdpClient udp, string pcId)
    {
        _udp = udp;
        _ask = Encoding.ASCII.GetBytes("COPYFERRY?" + pcId);
        _here = Encoding.ASCII.GetBytes("COPYFERRY!" + pcId);
        _ = AnswerLoopAsync();
        NetworkChange.NetworkAddressChanged += OnAddressChanged;
        Announce();
    }

    /// <summary>The UDP port it answers on: the same number as the server's TCP port.</summary>
    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    /// <summary>Null when the UDP port is taken: the app still works, phones just cannot look it up.</summary>
    public static Discovery? TryStart(string pcId, int port, IPAddress? bindTo = null)
    {
        try { return new Discovery(new UdpClient(new IPEndPoint(bindTo ?? IPAddress.Any, port)) { EnableBroadcast = true }, pcId); }
        catch (SocketException) { return null; }
    }

    /// <summary>"PC &lt;id&gt; is here" to the LAN, so phones that are retrying connect now instead of at their next try.</summary>
    // shortcut: Windows sends 255.255.255.255 out of the preferred adapter only; send per adapter if PCs with two LANs need it.
    public void Announce()
    {
        try { _udp.Send(_here, new IPEndPoint(IPAddress.Broadcast, PhonePort)); }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { } // no network right now
    }

    void OnAddressChanged(object? sender, EventArgs e) => Announce();

    async Task AnswerLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var r = await _udp.ReceiveAsync(_cts.Token);
                if (r.Buffer.AsSpan().SequenceEqual(_ask)) await _udp.SendAsync(_here, r.RemoteEndPoint, _cts.Token);
            }
            catch (SocketException) { } // Windows reports an earlier unreachable send here; keep listening
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
        }
    }

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= OnAddressChanged;
        _cts.Cancel();
        _udp.Dispose();
    }
}
