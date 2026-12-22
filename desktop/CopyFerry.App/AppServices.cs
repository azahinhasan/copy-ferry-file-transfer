using CopyFerry.Core.Clipboard;
using CopyFerry.Core.Pairing;
using CopyFerry.Core.Transfers;
using CopyFerry.Core.Storage;
using CopyFerry.Server;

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
    int Port)
{
    /// <summary>Paired devices with a live connection right now.</summary>
    public IReadOnlyList<Device> Connected => Devices.List().Where(d => Hub.IsConnected(d.Id)).ToList();
}
