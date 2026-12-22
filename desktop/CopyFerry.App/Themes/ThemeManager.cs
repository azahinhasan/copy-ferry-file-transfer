using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CopyFerry.App.Themes;

public enum AppTheme { System, Light, Dark }

/// <summary>Swaps Light.xaml / Dark.xaml in the app resources and follows the Windows app theme.</summary>
public static class ThemeManager
{
    static AppTheme _mode = AppTheme.System;
    static ResourceDictionary? _current;

    public static bool IsDark { get; private set; }

    public static void Init(AppTheme mode)
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General && _mode == AppTheme.System)
                Application.Current.Dispatcher.Invoke(() => Apply(_mode));
        };
        Apply(mode);
    }

    public static void Apply(AppTheme mode)
    {
        _mode = mode;
        IsDark = mode == AppTheme.Dark || (mode == AppTheme.System && SystemUsesDark());
        var dict = new ResourceDictionary { Source = new Uri($"/Themes/{(IsDark ? "Dark" : "Light")}.xaml", UriKind.Relative) };
        var merged = Application.Current.Resources.MergedDictionaries;
        if (_current != null) merged.Remove(_current);
        merged.Insert(0, dict);
        _current = dict;
        foreach (Window w in Application.Current.Windows) ApplyTitleBar(w);
    }

    static bool SystemUsesDark() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    /// <summary>Dark title bar to match the theme. Call once the window has a handle.</summary>
    public static void ApplyTitleBar(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == 0) return;
        int dark = IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);
}
