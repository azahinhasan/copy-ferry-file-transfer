using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Strings;
using CopyFerry.App.Views;
using System.Collections.ObjectModel;
using System.Windows;

namespace CopyFerry.App.ViewModels;

public sealed record DeviceItem(string Id, string Name, string Detail, bool Connected);

/// <summary>D-09 Devices.</summary>
public sealed partial class DevicesViewModel(AppServices s, Action openPairing) : PageViewModel("Nav.Devices")
{
    public ObservableCollection<DeviceItem> Items { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasItems))] public partial bool IsEmpty { get; set; } = true;
    public bool HasItems => !IsEmpty;

    public void Refresh()
    {
        Items.Clear();
        foreach (var d in s.Devices.List())
        {
            var connected = s.Hub.IsConnected(d.Id);
            var state = Text.Get(connected ? "Status.Connected" : "Status.Offline");
            Items.Add(new DeviceItem(d.Id, d.Name, $"{state} · {Text.Format("Devices.PairedOn", d.PairedAt.LocalDateTime)}", connected));
        }
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    void Pair() => openPairing();

    [RelayCommand]
    async Task Unpair(DeviceItem item)
    {
        if (MessageDialog.Confirm(Text.Get("Devices.Unpair"), Text.Format("Devices.UnpairConfirm", item.Name), Text.Get("Devices.Unpair")))
            await s.Hub.UnpairAsync(item.Id);
    }
}
