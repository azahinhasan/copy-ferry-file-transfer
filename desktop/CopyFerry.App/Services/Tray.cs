using CopyFerry.App.Strings;
using CopyFerry.App.Themes;
using Microsoft.Win32;
using System.Windows;
using Forms = System.Windows.Forms;

namespace CopyFerry.App.Services;

/// <summary>
/// The tray icon (REDESIGN section 8): Open and Quit, and notifications while the window is in the background.
/// The icon follows the taskbar colour and changes live.
/// </summary>
public sealed class Tray : IDisposable
{
    readonly Forms.NotifyIcon _icon;
    readonly MainWindow _window;
    bool _light;

    public Tray(MainWindow window)
    {
        _window = window;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Text.Get("Tray.Open"), null, (_, _) => window.Reveal());
        menu.Items.Add(Text.Get("Tray.Quit"), null, (_, _) => Quit());
        menu.Opened += (_, _) => ThemeManager.SquareCorners(menu.Handle);
        _icon = new Forms.NotifyIcon { Text = Text.Get("App.Name"), ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) window.Reveal(); };
        _icon.BalloonTipClicked += (_, _) => window.Reveal();
        SetIcon(force: true);
        SystemEvents.UserPreferenceChanged += OnPreference;
    }

    void OnPreference(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) Application.Current.Dispatcher.BeginInvoke(() => SetIcon());
    }

    /// <summary>Dark ink on a light taskbar, light ink on a dark one.</summary>
    void SetIcon(bool force = false)
    {
        var light = ThemeManager.TaskbarIsLight();
        if (!force && light == _light) return;
        _light = light;
        var name = light ? "tray_for_light_taskbar.ico" : "tray_for_dark_taskbar.ico";
        using var s = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/{name}")).Stream;
        var old = _icon.Icon;
        _icon.Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
        old?.Dispose();
    }

    /// <summary>Shows a notification when they are on and the window is not in front.</summary>
    public void Notify(string text)
    {
        if (!Prefs.Notifications || _window.IsActive) return;
        _icon.ShowBalloonTip(4000, Text.Get("App.Name"), text, Forms.ToolTipIcon.None);
    }

    void Quit()
    {
        _window.Quitting = true;
        _window.Close();
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnPreference;
        _icon.Visible = false;
        _icon.Dispose();
    }
}
