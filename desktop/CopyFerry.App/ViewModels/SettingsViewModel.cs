using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using System.IO;
using System.Windows;

namespace CopyFerry.App.ViewModels;

/// <summary>D-08 Settings. Changes apply at once (UC-20). The other options arrive in M7.</summary>
public sealed partial class SettingsViewModel(AppServices s) : PageViewModel("Nav.Settings")
{
    [ObservableProperty] public partial bool StartWithWindows { get; set; } = WindowsShell.StartsWithWindows;
    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial string? HistoryMessage { get; set; }

    public string SaveFolder => s.Transfers.SaveRoot;

    partial void OnStartWithWindowsChanged(bool value)
    {
        try
        {
            WindowsShell.SetStartWithWindows(value);
            s.Settings.Set("startWithWindows", value ? "on" : "off");
            Message = null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException)
        {
            Message = Text.Get("Settings.StartupBlocked"); // e.g. blocked by company policy
        }
    }

    /// <summary>Asks first (SPEC section 14). Files on disk are not touched.</summary>
    [RelayCommand]
    void ClearHistory()
    {
        var ok = MessageBox.Show(Text.Get("Settings.ClearHistoryConfirm"), Text.Get("Settings.ClearHistory"),
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (ok != MessageBoxResult.OK) return;
        s.History.Clear();
        HistoryMessage = Text.Get("Settings.HistoryCleared");
    }

    [RelayCommand]
    void OpenSaveFolder()
    {
        Directory.CreateDirectory(SaveFolder);
        WindowsShell.Open(SaveFolder);
    }
}
