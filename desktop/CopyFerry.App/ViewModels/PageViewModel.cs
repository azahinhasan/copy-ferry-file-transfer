using CommunityToolkit.Mvvm.ComponentModel;
using CopyFerry.App.Strings;

namespace CopyFerry.App.ViewModels;

/// <summary>A page reachable from the sidebar.</summary>
public abstract class PageViewModel(string titleKey) : ObservableObject
{
    public string Title { get; } = Text.Get(titleKey);
}

/// <summary>Pages from later milestones (clipboard, history, settings).</summary>
public sealed class PlaceholderViewModel(string titleKey) : PageViewModel(titleKey);
