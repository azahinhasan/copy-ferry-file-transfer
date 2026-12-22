using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CopyFerry.App.Services;

/// <summary>
/// Watches the Windows clipboard with AddClipboardFormatListener (SPEC section 10) and skips content that password
/// managers mark as private. Must be created on the UI thread once the window has a handle.
/// </summary>
public sealed class ClipboardMonitor : IDisposable
{
    const int WM_CLIPBOARDUPDATE = 0x031D;
    readonly nint _hwnd;
    readonly HwndSource _source;
    readonly Action<string> _onText;

    public ClipboardMonitor(Window window, Action<string> onText)
    {
        _onText = onText;
        _hwnd = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(_hwnd);
        _source.AddHook(WndProc);
        AddClipboardFormatListener(_hwnd);
    }

    nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE && ReadText() is { } text) _onText(text);
        return 0;
    }

    /// <summary>Plain text on the clipboard, or null when there is none or it must not leave this PC.</summary>
    public static string? ReadText() => Retry(() =>
    {
        // Password managers mark copies with these formats (SPEC section 10, UC-16).
        if (Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing") || Clipboard.ContainsData("Clipboard Viewer Ignore")) return null;
        if (Clipboard.GetData("CanIncludeInClipboardHistory") is MemoryStream ms && ms.Length >= 4 && BitConverter.ToInt32(ms.ToArray(), 0) == 0) return null;
        return Clipboard.ContainsText() ? Clipboard.GetText() : null;
    }, null);

    public static bool SetText(string text) => Retry(() => { Clipboard.SetDataObject(text, true); return true; }, false);

    // Another program can hold the clipboard open for a moment (CLIPBRD_E_CANT_OPEN).
    static T Retry<T>(Func<T> read, T fallback)
    {
        for (var i = 0; i < 5; i++)
        {
            try { return read(); }
            catch (COMException) { Thread.Sleep(40); }
            catch (ExternalException) { Thread.Sleep(40); }
        }
        return fallback;
    }

    public void Dispose()
    {
        RemoveClipboardFormatListener(_hwnd);
        _source.RemoveHook(WndProc);
    }

    [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(nint hwnd);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RemoveClipboardFormatListener(nint hwnd);
}
