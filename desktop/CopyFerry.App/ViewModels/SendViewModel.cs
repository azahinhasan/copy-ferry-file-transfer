using CommunityToolkit.Mvvm.ComponentModel;

namespace CopyFerry.App.ViewModels;

/// <summary>D-01 Home, send / D-02 No device paired.</summary>
public sealed partial class SendViewModel() : PageViewModel("Nav.Send")
{
    [ObservableProperty] public partial bool HasDevice { get; set; }
}
