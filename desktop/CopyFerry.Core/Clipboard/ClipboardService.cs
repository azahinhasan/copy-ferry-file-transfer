using CopyFerry.Core.Protocol;
using System.Security.Cryptography;
using System.Text;

namespace CopyFerry.Core.Clipboard;

public sealed record ClipboardItem(string Id, string Text, bool FromPhone, DateTimeOffset At);

/// <summary>
/// Clipboard rules (SPEC section 10) without any Windows code, so they can be tested:
/// size limit, echo prevention, pause, and the D-06 history list.
/// </summary>
public sealed class ClipboardService(TimeProvider time)
{
    public const int MaxBytes = 1024 * 1024;
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(1); // clipboardHistory default

    readonly Lock _lock = new();
    readonly List<ClipboardItem> _items = [];
    string? _lastHash; // last text sent or applied; never sent again (stops echo loops)

    /// <summary>History changed.</summary>
    public event Action? Changed;

    /// <summary>"Pause sync" on D-06: nothing is sent or applied, settings stay as they are.</summary>
    public bool Paused { get; set; }

    public IReadOnlyList<ClipboardItem> Items
    {
        get { lock (_lock) { Prune(); return [.. _items]; } }
    }

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// Text was copied on this PC. Returns what to send, or null to skip: paused, empty, too large, or the
    /// text we just applied from the phone. <paramref name="manual"/> (the Send button) ignores the echo rule and pause.
    /// </summary>
    public ClipboardData? OnLocalCopy(string? text, bool manual = false)
    {
        if (string.IsNullOrEmpty(text) || Encoding.UTF8.GetByteCount(text) > MaxBytes) return null;
        if (Paused && !manual) return null;
        var hash = Hash(text);
        lock (_lock)
        {
            if (!manual && hash == _lastHash) return null;
            _lastHash = hash;
            Remember(text, fromPhone: false);
        }
        return new ClipboardData(text, hash, "pc");
    }

    /// <summary>Text arrived from the phone. Returns the text to put on the Windows clipboard, or null.</summary>
    public string? OnRemote(ClipboardData? data)
    {
        if (Paused || data?.Text is not { Length: > 0 } text || Encoding.UTF8.GetByteCount(text) > MaxBytes) return null;
        lock (_lock)
        {
            _lastHash = Hash(text); // our clipboard listener will see this text next: do not send it back
            Remember(text, fromPhone: true);
        }
        return text;
    }

    /// <summary>About to put <paramref name="text"/> on the clipboard ourselves (history "Copy"): do not send it on.</summary>
    public void Applying(string text)
    {
        lock (_lock) _lastHash = Hash(text);
    }

    public void Delete(string id)
    {
        lock (_lock) _items.RemoveAll(i => i.Id == id);
        Changed?.Invoke();
    }

    void Remember(string text, bool fromPhone)
    {
        _items.RemoveAll(i => i.Text == text); // the same text moves to the top instead of repeating
        _items.Insert(0, new ClipboardItem(Guid.NewGuid().ToString(), text, fromPhone, time.GetLocalNow()));
        Prune();
        Changed?.Invoke();
    }

    // shortcut: history lives in memory (1 day, the default); persist it in clipboard_items with the History setting in M7.
    void Prune() => _items.RemoveAll(i => time.GetLocalNow() - i.At > KeepFor);
}
