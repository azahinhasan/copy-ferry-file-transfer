using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using System.IO;

namespace CopyFerry.App.ViewModels;

/// <summary>D-08 Settings. Changes apply at once (UC-20). The other options arrive in M7.</summary>
public sealed partial class SettingsViewModel(AppServices s) : PageViewModel("Nav.Settings")
{
    [ObservableProperty] public partial bool StartWithWindows { get; set; } = WindowsShell.StartsWithWindows;
    [ObservableProperty] public partial string? Message { get; set; }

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

    [RelayCommand]
    void OpenSaveFolder()
    {
        Directory.CreateDirectory(SaveFolder);
        WindowsShell.Open(SaveFolder);
    }
}
