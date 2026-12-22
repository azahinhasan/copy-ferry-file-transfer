using CommunityToolkit.Mvvm.ComponentModel;
using CopyFerry.App.Strings;
using CopyFerry.Core.Transfers;
using System.Diagnostics;
using System.IO;

namespace CopyFerry.App.ViewModels;

/// <summary>One row of the Recent list on D-01: "Sending · 64% · 24 MB/s · 8 s left".</summary>
public sealed partial class TransferItemViewModel(Transfer t) : ObservableObject
{
    readonly Stopwatch _clock = Stopwatch.StartNew();
    long _lastBytes;
    double _lastSeconds;
    double _speed; // bytes per second, smoothed
    double? _startedAt; // seconds on _clock when bytes started moving
    string? _average; // " · 11 MB/s" once done

    public Transfer Transfer { get; } = t;
    public bool Incoming => Transfer.Direction == TransferDirection.Incoming;

    public string Name { get; } = t.Files.Count == 1
        ? Path.GetFileName(t.Files[0].Info.RelativePath)
        : Text.Format("Transfer.Files", t.Files[0].Info.RelativePath.Split('/')[0], t.Files.Count);

    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial double Percent { get; set; }
    [ObservableProperty] public partial bool IsActive { get; set; }
    [ObservableProperty] public partial bool IsFailed { get; set; }
    [ObservableProperty] public partial bool CanOpen { get; set; }

    public string? FirstSavedFile => Transfer.Files.FirstOrDefault(f => f.SavedPath != null)?.SavedPath;

    /// <summary>A single received file opens itself; several open their folder.</summary>
    public string? OpenPath => Transfer.Files.Count == 1 ? FirstSavedFile
        : FirstSavedFile is { } f ? Path.GetDirectoryName(f) : null;

    public void Tick()
    {
        var t = Transfer;
        IsActive = t.IsActive;
        IsFailed = t.State == TransferState.Failed;
        CanOpen = Incoming && t.State == TransferState.Done;
        Percent = t.TotalBytes == 0 ? (t.State == TransferState.Done ? 100 : 0) : 100.0 * t.DoneBytes / t.TotalBytes;

        var now = _clock.Elapsed.TotalSeconds;
        if (t.State == TransferState.Transferring) _startedAt ??= now;
        // A finished row keeps the average speed; a file too quick to time gets none.
        if (t.State == TransferState.Done && _average == null)
            _average = now - (_startedAt ?? 0) is var secs and > 0.05 ? " · " + Size((long)(t.TotalBytes / secs)) + "/s" : "";
        if (now - _lastSeconds >= 0.5)
        {
            var instant = (t.DoneBytes - _lastBytes) / (now - _lastSeconds);
            _speed = _speed == 0 ? instant : _speed * 0.7 + instant * 0.3;
            _lastBytes = t.DoneBytes;
            _lastSeconds = now;
        }

        Status = t.State switch
        {
            TransferState.Waiting => Text.Get(Incoming ? "Transfer.Starting" : "Transfer.WaitingPhone"),
            TransferState.Transferring => Text.Format(Incoming ? "Transfer.Receiving" : "Transfer.Sending",
                (int)Percent, Size(t.DoneBytes), Size(t.TotalBytes), Speed(), TimeLeft(t)),
            TransferState.Done => Text.Format(Incoming ? "Transfer.Received" : "Transfer.Sent", Size(t.TotalBytes)) + _average,
            TransferState.Cancelled => Text.Get("Transfer.Cancelled"),
            _ => Text.Format("Transfer.Failed", ErrorText(t.ErrorCode)),
        };
    }

    string Speed() => _speed > 0 ? Size((long)_speed) + "/s" : "…";

    string TimeLeft(Transfer t)
    {
        if (_speed < 1) return "…";
        var s = (t.TotalBytes - t.DoneBytes) / _speed;
        return s < 60 ? Text.Format("Transfer.Seconds", Math.Ceiling(s)) : Text.Format("Transfer.Minutes", Math.Ceiling(s / 60));
    }

    public static string ErrorText(string? code)
    {
        var key = $"Error.{code}";
        var text = Text.Get(key);
        return text == key ? Text.Get("Error.FAILED") : text;
    }

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB",
    };
}
