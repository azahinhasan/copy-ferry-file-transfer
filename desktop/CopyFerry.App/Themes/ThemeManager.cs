using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CopyFerry.App.Themes;

/// <summary>The theme setting. System follows Windows light or dark and never picks Warm (REDESIGN section 2).</summary>
public enum AppTheme { System, Light, Dark, Warm }

/// <summary>
/// Theme tokens (REDESIGN section 2) as app-wide brushes. Each token is one mutable brush whose colour animates,
/// so a theme change fades every screen in 350 ms without swapping dictionaries.
/// </summary>
public static class ThemeManager
{
    public static readonly string[] Tokens = ["Bg", "Text", "Muted", "Nav", "Line", "Accent", "OnAccent", "Tint", "Ok"];

    static readonly Dictionary<AppTheme, string[]> Palettes = new()
    {
        //                     Bg         Text       Muted      Nav        Line       Accent     OnAccent   Tint       Ok
        [AppTheme.Light] = ["#FFFFFF", "#0C0C0C", "#66665F", "#3A3A36", "#E2E2DE", "#C93F08", "#FFFFFF", "#F4F4F1", "#15803D"],
        [AppTheme.Dark] = ["#111111", "#F5F5F2", "#A0A09A", "#CFCFC9", "#2D2D2C", "#FF6A33", "#111111", "#1E1E1D", "#4ADE80"],
        [AppTheme.Warm] = ["#F8F1E6", "#2B1D14", "#6F5B4A", "#4D3A2C", "#E0D1BB", "#B8431A", "#FFF8EE", "#EEE2D0", "#3F6212"],
    };

    static readonly Dictionary<string, SolidColorBrush> Brushes = [];
    static AppTheme _mode = AppTheme.System;

    public static AppTheme Mode => _mode;
    /// <summary>The palette in use: System resolved to Light or Dark.</summary>
    public static AppTheme Effective { get; private set; } = AppTheme.Light;
    public static bool IsDark => Effective == AppTheme.Dark;
    public static event Action? Changed;

    public static void Init(AppTheme mode)
    {
        var res = Application.Current.Resources;
        foreach (var t in Tokens) Brushes[t] = new SolidColorBrush();
        // Colours are always set through a held animation: an animated brush cannot be frozen,
        // and application resources would otherwise freeze it (then it could never change).
        Apply(mode, animate: false);
        foreach (var t in Tokens) res[t] = Brushes[t];
        // Inter is bundled; Nirmala UI covers Bangla file names, Segoe UI anything else.
        res["Font"] = new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Inter, Nirmala UI, Segoe UI");
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General && _mode == AppTheme.System)
                Application.Current.Dispatcher.Invoke(() => Apply(_mode));
        };
    }

    public static AppTheme Parse(string? value) => Enum.TryParse<AppTheme>(value, true, out var t) ? t : AppTheme.System;

    public static void Apply(AppTheme mode, bool animate = true)
    {
        _mode = mode;
        Effective = mode != AppTheme.System ? mode : SystemUsesDark() ? AppTheme.Dark : AppTheme.Light;
        var colors = Palettes[Effective];
        var fade = animate && Motion.Enabled;
        for (var i = 0; i < Tokens.Length; i++)
        {
            var b = Brushes[Tokens[i]];
            var to = (Color)ColorConverter.ConvertFromString(colors[i]);
            b.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(fade ? 350 : 0)));
        }
        foreach (Window w in Application.Current.Windows) ApplyTitleBar(w, colors);
        Changed?.Invoke();
    }

    static bool SystemUsesDark() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    /// <summary>True when the taskbar is light, so the tray needs the dark-ink icon (REDESIGN section 8).</summary>
    public static bool TaskbarIsLight() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;

    /// <summary>The one corner radius (Themes/Controls.xaml), for shapes built in code.</summary>
    public static CornerRadius Radius => (CornerRadius)Application.Current.FindResource("Radius");

    /// <summary>Asks Windows 11 not to round the window's corners. Windows 10 returns an error, which is ignored.</summary>
    public static void SquareCorners(nint hwnd)
    {
        int square = 1; // DWMWCP_DONOTROUND
        DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref square, sizeof(int));
    }

    /// <summary>Paints the title bar in the theme's colours, not the Windows accent, and squares the corners. Call once the window has a handle.</summary>
    public static void ApplyTitleBar(Window w) => ApplyTitleBar(w, Palettes[Effective]);

    /// <summary>The text options MainWindow.xaml sets, for windows built in code (REDESIGN section 3).</summary>
    public static void SmoothText(Window w)
    {
        TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(w, TextRenderingMode.Grayscale);
        TextOptions.SetTextHintingMode(w, TextHintingMode.Auto);
    }

    static void ApplyTitleBar(Window w, string[] colors)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == 0) return;
        SquareCorners(hwnd);
        int dark = IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
        // Windows 11 only; Windows 10 ignores these and keeps the dark/light caption above.
        SetColor(hwnd, 34 /* DWMWA_BORDER_COLOR */, colors[Array.IndexOf(Tokens, "Line")]);
        SetColor(hwnd, 35 /* DWMWA_CAPTION_COLOR */, colors[0]);
        SetColor(hwnd, 36 /* DWMWA_TEXT_COLOR */, colors[1]);
    }

    static void SetColor(nint hwnd, int attr, string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        int colorref = c.R | (c.G << 8) | (c.B << 16); // COLORREF is 0x00BBGGRR
        DwmSetWindowAttribute(hwnd, attr, ref colorref, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);
}
