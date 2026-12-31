using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.App.Views;
using CopyFerry.Core.Pairing;
using System.Windows.Threading;

namespace CopyFerry.App.ViewModels;

/// <summary>The window: sidebar pages (Send, Clipboard, History, Devices, Settings) and the device chip.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    readonly AppServices _s;
    string? _shownId;
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public MainViewModel(AppServices s)
    {
        _s = s;
        Actions = new RowActions(s);
        Send = new SendViewModel(s, Actions, Chip);
        Clipboard = new ClipboardViewModel(s, Chip);
        History = new HistoryViewModel(s, Actions);
        Devices = new DevicesViewModel(s, Chip);
        Pages = [Send, Clipboard, History, Devices, new SettingsViewModel(s)];
        SelectedPage = Send;

        Actions.Sent += () => SelectedPage = Send; // progress shows on Send
        _tick.Tick += (_, _) => Actions.Tick();
        _tick.Start();
        // Store and hub events arrive on server threads.
        s.Devices.Changed += () => RowActions.OnUi(Refresh);
        s.Hub.Changed += () => RowActions.OnUi(Refresh);
        s.Transfers.Changed += () => RowActions.OnUi(Refresh); // chip shows Transferring while files move
        s.Pairing.Requested += r => RowActions.OnUi(() => _ = AskAllow(r));
        Refresh();
    }

    public RowActions Actions { get; }
    public ChipViewModel Chip { get; } = new();
    public SendViewModel Send { get; }
    public ClipboardViewModel Clipboard { get; }
    public HistoryViewModel History { get; }
    public DevicesViewModel Devices { get; }
    public IReadOnlyList<PageViewModel> Pages { get; }

    [ObservableProperty] public partial PageViewModel SelectedPage { get; set; }

    partial void OnSelectedPageChanged(PageViewModel value)
    {
        if (value == History) History.Apply(); // "Today" stays right after midnight
    }

    [RelayCommand]
    void ShowDevices() => SelectedPage = Devices;

    async Task AskAllow(PairingRequest r)
    {
        if (Ui.Host?.Dialog is PairView qr) Ui.Close(qr, false);
        Devices.StopPairing();
        Ui.Reveal();
        var dialog = DialogContent.Allow(r.Name, r.Code);
        // Closes itself if the phone gives up or 60 s pass.
        _ = PairingService.WhenDecided(r).ContinueWith(_ => RowActions.OnUi(() => Ui.Close(dialog, false)));
        var allow = await Ui.Show(dialog);
        _s.Pairing.Decide(r.Id, allow);
        if (allow) Ui.Toast(Text.Format("Paired", r.Name));
        SelectedPage = allow ? Send : Devices;
    }

    /// <summary>Files are moving (or waiting their turn): the active device cannot change until they finish.</summary>
    public bool IsBusy => _s.Transfers.All.Any(t => t.IsActive);

    /// <summary>Paired devices for the chip's menu, with which one is active.</summary>
    public IReadOnlyList<(string Id, string Name, bool Connected, bool Active)> DeviceChoices()
    {
        var active = _s.Active?.Id;
        return _s.Devices.List().Select(d => (d.Id, d.Name, _s.Hub.IsConnected(d.Id), d.Id == active)).ToList();
    }

    /// <summary>Sends now go to this device only (remembered).</summary>
    public void MakeActive(string id)
    {
        _s.Settings.Set(AppServices.ActiveKey, id);
        Refresh();
    }

    /// <summary>
    /// Files picked with "Send with Copy Ferry" in Explorer. <paramref name="deviceId"/> is empty for the active
    /// device. True when they were sent; otherwise they wait in Ready to send and the window comes forward.
    /// </summary>
    public bool SendFromMenu(string deviceId, IReadOnlyList<string> paths)
    {
        if (deviceId != _s.Active?.Id && _s.Devices.List().Any(d => d.Id == deviceId))
        {
            if (IsBusy)
            {
                Ui.Reveal();
                Ui.Toast(Text.Get("Chip.Busy"));
                return false;
            }
            MakeActive(deviceId);
        }
        SelectedPage = Send;
        if (Send.CanSend && !Prefs.ReviewFirst) return Send.SendNow(paths);
        Send.Hold(paths);
        Ui.Reveal();
        if (!Send.CanSend) Ui.Toast(Text.Get(Chip.HasDevice ? "Menu.Waiting" : "Send.NoDevice"));
        return false;
    }

    void Refresh()
    {
        var list = _s.Devices.List();
        var shown = _s.Active;
        if (shown?.Id != _shownId)
        {
            _shownId = shown?.Id;
            Actions.Refilter();
            Clipboard.Refresh();
        }
        Chip.HasDevice = shown != null;
        Chip.Connected = shown != null && _s.Hub.IsConnected(shown.Id);
        Chip.Name = shown?.Name ?? Text.Get("Status.NoDevice");
        Chip.StateText = Text.Get(shown == null ? "Status.PairHint" : IsBusy ? "Status.Transferring" : Chip.Connected ? "Status.Connected" : "Status.Offline");
        Send.CanSend = Chip.Connected;
        Send.RefreshHint();
        Clipboard.CanSend = Chip.Connected;
        Devices.Refresh();
    }
}
