using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.App.Views;
using CopyFerry.Core.Updates;
using System.Net.Http;
using System.Reflection;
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

    static readonly HttpClient Http = Updater.CreateClient();
    static readonly Version Current = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
    Release? _release;

    public string VersionText => Text.Format("Settings.Version", Current.ToString(3));
    [ObservableProperty] public partial string UpdateButton { get; set; } = Text.Get("Settings.CheckUpdates");
    [ObservableProperty] public partial string? UpdateStatus { get; set; }

    /// <summary>First click checks the latest GitHub release; once one is found, the next click installs it and restarts.</summary>
    [RelayCommand]
    async Task Update()
    {
        try
        {
            if (_release == null)
            {
                UpdateStatus = Text.Get("Settings.Checking");
                var r = await Updater.LatestAsync(Http);
                if (r == null) { UpdateStatus = Text.Get("Settings.NoRelease"); return; }
                if (!Updater.IsNewer(r, Current)) { UpdateStatus = Text.Get("Settings.UpToDate"); return; }
                _release = r;
                UpdateButton = Text.Format("Settings.UpdateTo", r.Version.ToString(3));
                UpdateStatus = Text.Format("Settings.UpdateReady", r.Version.ToString(3));
                return;
            }
            if (WindowsShell.UpdateTarget is not { } exe) { WindowsShell.Open(Updater.ReleasesPage); return; }
            if (s.Transfers.All.Any(t => t.IsActive) && !MessageDialog.Confirm(Text.Get("Settings.Updates"), Text.Get("Settings.UpdateBusy"), UpdateButton))
                return;
            var file = exe + ".new"; // same folder, so the swap is a rename
            await Updater.DownloadAsync(Http, _release.AssetUrl(Updater.ExeName), file, new Progress<double>(p => UpdateStatus = Text.Format("Settings.Downloading", (int)(p * 100))));
            WindowsShell.InstallUpdate(file);
            Application.Current.Shutdown();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { UpdateStatus = Text.Get("Settings.UpdateOffline"); }
        catch (InvalidDataException) { UpdateStatus = Text.Get("Settings.UpdateCorrupt"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { UpdateStatus = Text.Get("Settings.UpdateCantWrite"); }
    }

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
        if (!MessageDialog.Confirm(Text.Get("Settings.ClearHistory"), Text.Get("Settings.ClearHistoryConfirm"), Text.Get("Settings.ClearHistory")))
            return;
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
