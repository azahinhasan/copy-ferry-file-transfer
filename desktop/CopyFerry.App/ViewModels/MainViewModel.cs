using CommunityToolkit.Mvvm.ComponentModel;
using CopyFerry.App.Strings;

namespace CopyFerry.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    public MainViewModel()
    {
        Send = new SendViewModel();
        Pages = [Send, new PlaceholderViewModel("Nav.Clipboard"), new PlaceholderViewModel("Nav.History"),
                 new PlaceholderViewModel("Nav.Devices"), new PlaceholderViewModel("Nav.Settings")];
        SelectedPage = Send;
        StatusTitle = Text.Get("Status.NoDevice");
    }

    public SendViewModel Send { get; }
    public IReadOnlyList<PageViewModel> Pages { get; }

    [ObservableProperty] public partial PageViewModel SelectedPage { get; set; }

    // Sidebar card: device name and its state.
    [ObservableProperty] public partial string StatusTitle { get; set; }
    [ObservableProperty] public partial string? StatusDetail { get; set; }
    [ObservableProperty] public partial bool StatusOk { get; set; }
}
