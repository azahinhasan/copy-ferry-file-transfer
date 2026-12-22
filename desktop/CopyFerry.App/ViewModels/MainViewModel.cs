using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Strings;
using CopyFerry.App.Views;
using CopyFerry.Core.Pairing;
using System.Windows;

namespace CopyFerry.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    readonly AppServices _s;

    public MainViewModel(AppServices s)
    {
        _s = s;
        Send = new SendViewModel(s);
        Devices = new DevicesViewModel(s, () => StartPairingCommand.Execute(null));
        Pair = new PairViewModel(s, () => SelectedPage = Devices);
        Pages = [Send, new ClipboardViewModel(s), new HistoryViewModel(s, Send, () => SelectedPage = Send), Devices, new SettingsViewModel(s)];
        SelectedPage = Send;

        // Store and hub events arrive on server threads.
        s.Devices.Changed += () => OnUi(Refresh);
        s.Hub.Changed += () => OnUi(Refresh);
        s.Pairing.Requested += r => OnUi(() => AskAllow(r));
        Refresh();
    }

    public SendViewModel Send { get; }
    public DevicesViewModel Devices { get; }
    public PairViewModel Pair { get; }
    public IReadOnlyList<PageViewModel> Pages { get; }

    [ObservableProperty] public partial PageViewModel SelectedPage { get; set; }

    // Sidebar card: device name and its state.
    [ObservableProperty] public partial string StatusTitle { get; set; } = "";
    [ObservableProperty] public partial string? StatusDetail { get; set; }
    [ObservableProperty] public partial bool StatusOk { get; set; }

    partial void OnSelectedPageChanged(PageViewModel oldValue, PageViewModel newValue)
    {
        if (oldValue == Pair && newValue != Pair) Pair.Stop();
        Refresh();
    }

    [RelayCommand]
    void StartPairing()
    {
        SelectedPage = Pair;
        Pair.NewCode();
    }

    void AskAllow(PairingRequest r)
    {
        Pair.Stop();
        var dialog = new AllowDialog(r.Name, r.Code) { Owner = Application.Current.MainWindow };
        // Closes itself if the phone gives up or 60 s pass.
        PairingService.WhenDecided(r).ContinueWith(_ => OnUi(() => { if (dialog.IsVisible) dialog.Close(); }));
        var allow = dialog.ShowDialog() == true;
        _s.Pairing.Decide(r.Id, allow);
        SelectedPage = allow ? Send : Devices;
    }

    void Refresh()
    {
        Devices.Refresh();
        var list = _s.Devices.List();
        Send.HasDevice = list.Count > 0;
        Send.CanSend = list.Any(d => _s.Hub.IsConnected(d.Id));

        if (SelectedPage == Pair)
        {
            StatusTitle = Text.Get("Status.Waiting");
            StatusDetail = null;
            return;
        }
        var shown = list.FirstOrDefault(d => _s.Hub.IsConnected(d.Id)) ?? list.FirstOrDefault();
        StatusTitle = shown?.Name ?? Text.Get("Status.NoDevice");
        StatusOk = shown != null && _s.Hub.IsConnected(shown.Id);
        StatusDetail = shown == null ? null : Text.Get(StatusOk ? "Status.Connected" : "Status.Offline");
    }

    static void OnUi(Action a) => Application.Current?.Dispatcher.BeginInvoke(a);
}
