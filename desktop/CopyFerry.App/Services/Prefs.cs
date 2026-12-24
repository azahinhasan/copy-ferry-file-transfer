using CopyFerry.Core.Storage;
using System.ComponentModel;

namespace CopyFerry.App.Services;

/// <summary>
/// Settings the whole app reacts to (REDESIGN sections 5 and 6), saved in the settings table.
/// Static so list rows, notifications and the tray can bind to them without plumbing.
/// </summary>
public static class Prefs
{
    static SettingsStore? _store;

    public static event EventHandler<PropertyChangedEventArgs>? StaticPropertyChanged;

    public static void Init(SettingsStore store)
    {
        _store = store;
        _hideNames = store.Get("hideNames") == "on";
        _askBeforeAccepting = store.Get("acceptFiles") == "ask";
        _keepInTray = store.Get("keepInTray") != "off";
        _notifications = store.Get("notifications") != "off";
        _reviewFirst = store.Get("afterAdding") == "review";
        _filesAtOnce = int.TryParse(store.Get("parallel"), out var n) ? Math.Clamp(n, 1, MaxAtOnce) : 2;
    }

    static bool _hideNames, _askBeforeAccepting, _reviewFirst, _keepInTray = true, _notifications = true;

    /// <summary>Blur or replace names in lists and notifications.</summary>
    public static bool HideNames { get => _hideNames; set => Save(ref _hideNames, value, "hideNames", nameof(HideNames)); }

    /// <summary>Accept files: Ask every time (false = Always).</summary>
    public static bool AskBeforeAccepting { get => _askBeforeAccepting; set => Save(ref _askBeforeAccepting, value, "acceptFiles", nameof(AskBeforeAccepting), "ask", "always"); }

    /// <summary>After adding files: Wait for Send (false = Send right away). Picked and dropped files wait in Ready to send.</summary>
    public static bool ReviewFirst { get => _reviewFirst; set => Save(ref _reviewFirst, value, "afterAdding", nameof(ReviewFirst), "review", "send"); }

    public static bool KeepInTray { get => _keepInTray; set => Save(ref _keepInTray, value, "keepInTray", nameof(KeepInTray)); }

    public static bool Notifications { get => _notifications; set => Save(ref _notifications, value, "notifications", nameof(Notifications)); }

    public const int MaxAtOnce = 4;
    static int _filesAtOnce = 2;

    /// <summary>How many files this PC sends at the same time; the rest wait in order.</summary>
    public static int FilesAtOnce
    {
        get => _filesAtOnce;
        set
        {
            value = Math.Clamp(value, 1, MaxAtOnce);
            if (_filesAtOnce == value) return;
            _filesAtOnce = value;
            _store?.Set("parallel", value.ToString());
            StaticPropertyChanged?.Invoke(null, new PropertyChangedEventArgs(nameof(FilesAtOnce)));
        }
    }

    static void Save(ref bool field, bool value, string key, string name, string on = "on", string off = "off")
    {
        if (field == value) return;
        field = value;
        _store?.Set(key, value ? on : off);
        StaticPropertyChanged?.Invoke(null, new PropertyChangedEventArgs(name));
    }
}
