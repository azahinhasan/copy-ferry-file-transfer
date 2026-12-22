using CommunityToolkit.Mvvm.ComponentModel;
using CopyFerry.App.Strings;

namespace CopyFerry.App.ViewModels;

/// <summary>A page in the sidebar, with its line icon.</summary>
public abstract class PageViewModel(string titleKey, string icon) : ObservableObject
{
    public string Title { get; } = Text.Get(titleKey);
    public string Icon { get; } = icon;
}

/// <summary>The device chip: the paired phone and whether it is connected (green dot) or offline (grey).</summary>
public sealed partial class ChipViewModel : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Spoken))] public partial string Name { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Spoken))] public partial string StateText { get; set; } = "";
    [ObservableProperty] public partial bool Connected { get; set; }
    [ObservableProperty] public partial bool HasDevice { get; set; }

    public string Spoken => $"{Name}, {StateText}";
}
