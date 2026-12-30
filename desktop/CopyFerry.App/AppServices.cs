using CopyFerry.Core.Clipboard;
using CopyFerry.Core.Pairing;
using CopyFerry.Core.Transfers;
using CopyFerry.Core.Storage;
using CopyFerry.Server;
using CopyFerry.Server.Network;

namespace CopyFerry.App;

/// <summary>Everything the view models need, built once in <see cref="App"/>.</summary>
public sealed record AppServices(
    SettingsStore Settings,
    DeviceStore Devices,
    PairingService Pairing,
    ConnectionHub Hub,
    TransferManager Transfers,
    HistoryStore History,
    ClipboardService Clipboard,
    string CertFingerprint,
    int Port,
    Discovery? Discovery = null)
{
    /// <summary>Paired devices with a live connection right now.</summary>
    public IReadOnlyList<Device> Connected => Devices.List().Where(d => Hub.IsConnected(d.Id)).ToList();

    public const string ActiveKey = "activeDevice";

    /// <summary>The device picked on the sidebar chip, else the first connected, else the first paired.</summary>
    public Device? Active
    {
        get
        {
            var list = Devices.List();
            var id = Settings.Get(ActiveKey);
            return list.FirstOrDefault(d => d.Id == id) ?? list.FirstOrDefault(d => Hub.IsConnected(d.Id)) ?? list.FirstOrDefault();
        }
    }

    /// <summary>Where files and Send clipboard go: the active device while it is connected. Never another device.</summary>
    public Device? Target => Active is { } d && Hub.IsConnected(d.Id) ? d : null;
}
