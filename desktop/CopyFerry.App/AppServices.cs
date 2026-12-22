using CopyFerry.Core.Pairing;
using CopyFerry.Core.Storage;
using CopyFerry.Server;

namespace CopyFerry.App;

/// <summary>Everything the view models need, built once in <see cref="App"/>.</summary>
public sealed record AppServices(
    SettingsStore Settings,
    DeviceStore Devices,
    PairingService Pairing,
    ConnectionHub Hub,
    string CertFingerprint,
    int Port);
