using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace CopyFerry.Server.Network;

public static class LocalAddresses
{
    /// <summary>IPv4 addresses the phone can try, for the QR code. Interfaces with a gateway (real LAN/Wi-Fi) first.</summary>
    public static IReadOnlyList<string> ForPairing() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => n.GetIPProperties())
            .OrderByDescending(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            .SelectMany(p => p.UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && !a.ToString().StartsWith("169.254."))
            .Select(a => a.ToString())
            .Distinct()
            .ToList();
}
