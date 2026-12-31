using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.App.Themes;
using CopyFerry.Core.Updates;
using Microsoft.Win32;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows;

namespace CopyFerry.App.ViewModels;

/// <summary>
/// Settings (REDESIGN section 5): Appearance, Files, General, Privacy, Updates. Changes apply at once (UC-20).
/// Only settings that work are shown.
/// </summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    public const string SaveFolderKey = "saveFolder";
    readonly AppServices _s;

    public SettingsViewModel(AppServices s) : base("Nav.Settings", "settings")
    {
        _s = s;
        Themes = Enum.GetValues<AppTheme>().Select(t => new Choice(t.ToString(), Text.Get($"Theme.{t}"), SetTheme)).ToList();
        Themes.First(c => c.Id == ThemeManager.Mode.ToString()).IsSelected = true;
        Accept = [new Choice("always", Text.Get("Accept.Always"), id => Prefs.AskBeforeAccepting = id == "ask"),
                  new Choice("ask", Text.Get("Accept.Ask"), id => Prefs.AskBeforeAccepting = id == "ask")];
        Accept[Prefs.AskBeforeAccepting ? 1 : 0].IsSelected = true;
        AfterAdding = [new Choice("send", Text.Get("After.Send"), id => Prefs.ReviewFirst = id == "review"),
                       new Choice("review", Text.Get("After.Review"), id => Prefs.ReviewFirst = id == "review")];
        AfterAdding[Prefs.ReviewFirst ? 1 : 0].IsSelected = true;
        AtOnce = Enumerable.Range(1, Prefs.MaxAtOnce).Select(n => new Choice(n.ToString(), n.ToString(), id => Prefs.FilesAtOnce = int.Parse(id))).ToList();
        AtOnce[Prefs.FilesAtOnce - 1].IsSelected = true;
    }

    public IReadOnlyList<Choice> Themes { get; }
    public IReadOnlyList<Choice> Accept { get; }
    public IReadOnlyList<Choice> AfterAdding { get; }
    public IReadOnlyList<Choice> AtOnce { get; }

    void SetTheme(string id)
    {
        var t = ThemeManager.Parse(id);
        _s.Settings.Set("theme", t.ToString().ToLowerInvariant());
        ThemeManager.Apply(t);
    }

    // ---- Files ----

    public string SaveFolder => _s.Transfers.SaveRoot;

    [RelayCommand]
    void ChangeFolder()
    {
        var dialog = new OpenFolderDialog { InitialDirectory = Directory.Exists(SaveFolder) ? SaveFolder : null, Title = Text.Get("Settings.SaveTo") };
        if (dialog.ShowDialog() != true) return;
        _s.Settings.Set(SaveFolderKey, dialog.FolderName);
        OnPropertyChanged(nameof(SaveFolder));
    }

    [RelayCommand]
    void OpenSaveFolder()
    {
        Directory.CreateDirectory(SaveFolder);
        WindowsShell.Open(SaveFolder);
    }

    // ---- General ----

    [ObservableProperty] public partial bool StartWithWindows { get; set; } = WindowsShell.StartsWithWindows;
    [ObservableProperty] public partial string? StartupMessage { get; set; }

    partial void OnStartWithWindowsChanged(bool value)
    {
        try
        {
            WindowsShell.SetStartWithWindows(value);
            _s.Settings.Set("startWithWindows", value ? "on" : "off");
            StartupMessage = null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException)
        {
            StartupMessage = Text.Get("Settings.StartupBlocked"); // e.g. blocked by company policy
        }
    }

    [ObservableProperty] public partial bool SendMenu { get; set; } = WindowsShell.SendMenuOn;

    partial void OnSendMenuChanged(bool value)
    {
        _s.Settings.Set(WindowsShell.SendMenuKey, value ? "on" : "off");
        try { WindowsShell.SetSendMenu(value, _s.Devices.List()); }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    // KeepInTray, Notifications and HideNames bind straight to Prefs.

    /// <summary>Asks first (SPEC section 14). Files on disk are not touched.</summary>
    [RelayCommand]
    Task ClearHistory() => RowActions.ConfirmClearAll(_s);

    // ---- Updates ----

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
            if (!WindowsShell.CanUpdate) { WindowsShell.Open(Updater.ReleasesPage); return; }
            if (_s.Transfers.All.Any(t => t.IsActive) &&
                !await Ui.Confirm(Text.Get("Settings.UpdateBusyTitle"), Text.Get("Settings.UpdateBusy"), UpdateButton, Text.Get("Common.Cancel")))
                return;
            var file = Path.Combine(Path.GetTempPath(), _release.SetupName);
            await Updater.DownloadAsync(Http, _release.AssetUrl(_release.SetupName), file, new Progress<double>(p => UpdateStatus = Text.Format("Settings.Downloading", (int)(p * 100))));
            WindowsShell.RunSetup(file);
            Application.Current.Shutdown();
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            // The release lacks the file this version asks for (it was renamed): fetch it from the page instead.
            WindowsShell.Open(Updater.ReleasesPage);
            UpdateStatus = Text.Get("Settings.UpdateMissing");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { UpdateStatus = Text.Get("Settings.UpdateOffline"); }
        catch (InvalidDataException) { UpdateStatus = Text.Get("Settings.UpdateCorrupt"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { UpdateStatus = Text.Get("Settings.UpdateCantWrite"); }
    }
}
