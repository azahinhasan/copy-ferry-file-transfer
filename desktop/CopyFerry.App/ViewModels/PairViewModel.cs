using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.Core.Protocol;
using CopyFerry.Core.Storage;
using CopyFerry.Server.Network;
using QRCoder;
using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CopyFerry.App.ViewModels;

/// <summary>Pair new device (dialog). The QR holds the JSON from SPEC section 7.</summary>
public sealed partial class PairViewModel(AppServices s) : ObservableObject
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    DateTimeOffset _expiresAt;
    bool _wired;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasQr))] public partial BitmapSource? Qr { get; set; }
    public bool HasQr => Qr != null;
    [ObservableProperty] public partial string Countdown { get; set; } = "";
    [ObservableProperty] public partial bool IsExpired { get; set; }
    [ObservableProperty] public partial string? Address { get; set; }
    [ObservableProperty] public partial bool HasNetwork { get; set; }

    [RelayCommand]
    public void NewCode()
    {
        if (!_wired) { _timer.Tick += (_, _) => Tick(); _wired = true; }
        var hosts = LocalAddresses.ForPairing();
        HasNetwork = hosts.Count > 0;
        // What to type for manual pairing; the port only when it is not the default.
        Address = hosts.FirstOrDefault() is { } h ? (s.Port == SettingsStore.DefaultPort ? h : $"{h}:{s.Port}") : null;
        var ticket = s.Pairing.OpenWindow();
        _expiresAt = ticket.ExpiresAt;
        var json = JsonSerializer.Serialize(new
        {
            v = Envelope.ProtocolVersion, id = s.Settings.PcId, name = s.Settings.DeviceName,
            hosts, port = s.Port, fp = s.CertFingerprint, token = ticket.Token,
        });
        Qr = Render(json);
        IsExpired = false;
        Tick();
        _timer.Start();
    }

    /// <summary>Stops the countdown; the token stays valid only for the request already in flight.</summary>
    public void Stop()
    {
        _timer.Stop();
        s.Pairing.CloseWindow();
    }

    [RelayCommand]
    static void Cancel() => Ui.Close(false);

    void Tick()
    {
        var left = _expiresAt - DateTimeOffset.UtcNow;
        if (left <= TimeSpan.Zero)
        {
            Stop();
            IsExpired = true;
            Qr = null;
            return;
        }
        Countdown = Text.Format("Pair.ExpiresIn", left.ToString(@"m\:ss"));
    }

    static BitmapSource Render(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8); // black on white with quiet zone: scans in dark mode too
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = new MemoryStream(png);
        img.EndInit();
        img.Freeze();
        return img;
    }
}
