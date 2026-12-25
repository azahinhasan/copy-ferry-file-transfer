using CopyFerry.Core.Protocol;
using System.Security.Cryptography;
using System.Text;

namespace CopyFerry.Core.Clipboard;

/// <summary>A clip. Pinned clips stay past the time limit.</summary>
/// <param name="DeviceId">The phone it came from or was sent to; null for automatic sync, which reaches every connected phone.</param>
public sealed record ClipboardItem(string Id, string Text, bool FromPhone, DateTimeOffset At, bool Pinned = false, string? DeviceId = null);

/// <summary>
/// Clipboard rules (SPEC section 10) without any Windows code, so they can be tested:
/// size limit, echo prevention, pause, and the D-06 history list. With a store, clips survive restarts.
/// </summary>
public sealed class ClipboardService
{
    public const int MaxBytes = 1024 * 1024;
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(1); // clipboardHistory default

    readonly Lock _lock = new();
    readonly List<ClipboardItem> _items = [];
    readonly TimeProvider time;
    readonly ClipboardStore? _store;

    public ClipboardService(TimeProvider time, ClipboardStore? store = null)
    {
        this.time = time;
        _store = store;
        if (store != null) { _items.AddRange(store.Load()); Prune(); }
    }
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
    public ClipboardData? OnLocalCopy(string? text, bool manual = false, string? deviceId = null)
    {
        if (string.IsNullOrEmpty(text) || Encoding.UTF8.GetByteCount(text) > MaxBytes) return null;
        if (Paused && !manual) return null;
        var hash = Hash(text);
        lock (_lock)
        {
            if (!manual && hash == _lastHash) return null;
            _lastHash = hash;
            Remember(text, fromPhone: false, deviceId);
        }
        return new ClipboardData(text, hash, "pc");
    }

    /// <summary>Text arrived from the phone. Returns the text to put on the Windows clipboard, or null.</summary>
    public string? OnRemote(ClipboardData? data, string? deviceId = null)
    {
        if (Paused || data?.Text is not { Length: > 0 } text || Encoding.UTF8.GetByteCount(text) > MaxBytes) return null;
        lock (_lock)
        {
            _lastHash = Hash(text); // our clipboard listener will see this text next: do not send it back
            Remember(text, fromPhone: true, deviceId);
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
        _store?.Delete(id);
        Changed?.Invoke();
    }

    public void Pin(string id, bool pinned)
    {
        ClipboardItem? item;
        lock (_lock)
        {
            var i = _items.FindIndex(x => x.Id == id);
            if (i < 0) return;
            item = _items[i] = _items[i] with { Pinned = pinned };
        }
        _store?.Save(item);
        Changed?.Invoke();
    }

    void Remember(string text, bool fromPhone, string? deviceId)
    {
        // The same text moves to the top instead of repeating, and stays pinned if it was.
        var old = _items.FirstOrDefault(i => i.Text == text);
        if (old != null) { _items.Remove(old); _store?.Delete(old.Id); }
        var item = new ClipboardItem(Guid.NewGuid().ToString(), text, fromPhone, time.GetLocalNow(), old?.Pinned == true, deviceId);
        _items.Insert(0, item);
        _store?.Save(item);
        Prune();
        Changed?.Invoke();
    }

    // shortcut: 1 day, the clipboardHistory default; the setting itself arrives with M7.
    void Prune()
    {
        var before = time.GetLocalNow() - KeepFor;
        if (_items.RemoveAll(i => !i.Pinned && i.At < before) > 0) _store?.Prune(before);
    }
}
