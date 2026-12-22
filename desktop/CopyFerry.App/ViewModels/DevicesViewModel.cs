using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.App.Views;
using System.Collections.ObjectModel;

namespace CopyFerry.App.ViewModels;

public sealed record DeviceItem(string Id, string Name, string Detail, bool Connected);

/// <summary>Devices (REDESIGN section 5): the connected phone, other paired devices, Pair new device. Unpair asks first.</summary>
public sealed partial class DevicesViewModel(AppServices s, ChipViewModel chip) : PageViewModel("Nav.Devices", "phone")
{
    readonly PairViewModel _pair = new(s);

    public ChipViewModel Chip { get; } = chip;
    public ObservableCollection<DeviceItem> Items { get; } = [];

    [ObservableProperty] public partial bool IsEmpty { get; set; } = true;

    public void Refresh()
    {
        Items.Clear();
        foreach (var d in s.Devices.List())
        {
            var connected = s.Hub.IsConnected(d.Id);
            var state = Text.Get(connected ? "Status.Connected" : "Status.Offline");
            Items.Add(new DeviceItem(d.Id, d.Name, Text.Format("Devices.PairedOn", state, d.PairedAt.LocalDateTime), connected));
        }
        IsEmpty = Items.Count == 0;
    }

    /// <summary>The QR dialog. Closes itself when a phone asks to pair (the Allow dialog takes over).</summary>
    [RelayCommand]
    async Task Pair()
    {
        _pair.NewCode();
        await Ui.Show(new PairView { DataContext = _pair });
        _pair.Stop();
    }

    public void StopPairing() => _pair.Stop();

    [RelayCommand]
    async Task Unpair(DeviceItem item)
    {
        if (!await Ui.Confirm(Text.Format("Devices.UnpairTitle", item.Name), Text.Get("Devices.UnpairBody"), Text.Get("Devices.Unpair"), Text.Get("Common.Cancel")))
            return;
        await s.Hub.UnpairAsync(item.Id);
        Ui.Toast(Text.Format("Devices.Unpaired", item.Name));
    }
}
