using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.Core.Storage;
using CopyFerry.Core.Transfers;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;

namespace CopyFerry.App.ViewModels;

public enum RowState { Waiting, Running, Done, Problem }

/// <summary>
/// A file row (REDESIGN section 5): type icon, name, status line, then percentage, tick or warning.
/// Clicking it does the main action: open a received file, or retry a failed send.
/// </summary>
public abstract partial class FileRowViewModel : ObservableObject
{
    protected FileRowViewModel(RowActions actions, string id, bool incoming, string firstPath, int fileCount)
    {
        Actions = actions;
        Id = id;
        Incoming = incoming;
        Name = fileCount <= 1 ? Path.GetFileName(firstPath) : Text.Format("Transfer.Files", firstPath.Split('/')[0], fileCount);
        Kind = KindOf(firstPath, fileCount);
        MainCommand = new RelayCommand(() => actions.Main(this));
        CancelCommand = new RelayCommand(() => actions.Cancel(this));
        SendAgainCommand = new RelayCommand(() => actions.SendAgain(this));
        ShowInFolderCommand = new RelayCommand(() => actions.ShowInFolder(this));
        RemoveCommand = new RelayCommand(() => actions.Remove(this));
    }

    public RowActions Actions { get; }
    public string Id { get; }
    public bool Incoming { get; }
    public string Name { get; }
    public string Kind { get; }

    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial string? Problem { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsRunning), nameof(IsDone), nameof(IsProblem), nameof(HasMenu))]
    public partial RowState State { get; set; }
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial string PercentText { get; set; } = "";

    public bool IsRunning => State is RowState.Running or RowState.Waiting;
    public bool IsDone => State == RowState.Done;
    public bool IsProblem => State == RowState.Problem;
    public bool HasMenu => !IsRunning;
    public bool CanSendAgain => !Incoming;
    public bool CanShowInFolder => Incoming;

    bool _fresh, _justDone;

    // Both are read once by the row template, then reset, so a page shown again does not replay them.
    /// <summary>A new transfer: the row slides in once.</summary>
    public bool Fresh { get { var f = _fresh; _fresh = false; return f; } set => _fresh = value; }
    /// <summary>Finished while on screen: the tick draws itself once.</summary>
    public bool JustDone { get { var f = _justDone; _justDone = false; return f; } set => _justDone = value; }

    public ICommand MainCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand SendAgainCommand { get; }
    public ICommand ShowInFolderCommand { get; }
    public ICommand RemoveCommand { get; }

    /// <summary>Saved files (received) or source files (sent), with their names inside the transfer.</summary>
    public abstract IReadOnlyList<(string? Local, string Relative)> Files();
    public abstract DateTimeOffset When { get; }
    public abstract bool Failed { get; }

    static readonly string[] Photos = [".jpg", ".jpeg", ".png", ".gif", ".webp", ".heic", ".bmp", ".tif", ".tiff", ".svg"];
    static readonly string[] Videos = [".mp4", ".mov", ".mkv", ".webm", ".avi", ".wmv", ".m4v", ".3gp"];
    static readonly string[] Audio = [".mp3", ".m4a", ".wav", ".ogg", ".flac", ".aac", ".wma", ".opus"];
    static readonly string[] Archives = [".zip", ".rar", ".7z", ".tar", ".gz"];

    public static string KindOf(string path, int count)
    {
        if (count > 1) return "folder";
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return Photos.Contains(ext) ? "photo" : Videos.Contains(ext) ? "video" : Audio.Contains(ext) ? "audio"
            : Archives.Contains(ext) ? "folder" : "doc";
    }

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB",
    };

    public static string ErrorText(string? code)
    {
        var text = Text.Get($"Error.{code}");
        return text.StartsWith("Error.", StringComparison.Ordinal) ? Text.Get("Error.FAILED") : text;
    }

    /// <summary>"Failed · tap to retry" on a send this PC can retry; otherwise the reason is the tooltip.</summary>
    protected void SetEnded(TransferState state, string? code)
    {
        State = RowState.Problem;
        var what = Text.Get(state == TransferState.Cancelled ? "Transfer.Cancelled" : "Transfer.Failed");
        Status = Incoming ? what : $"{what} · {Text.Get("Transfer.Retry")}";
        Problem = state == TransferState.Cancelled ? null : ErrorText(code);
    }
}

/// <summary>A transfer in this session: progress, speed and time left update four times a second.</summary>
public sealed class LiveRowViewModel(RowActions actions, Transfer t)
    : FileRowViewModel(actions, t.Id, t.Direction == TransferDirection.Incoming, t.Files[0].Info.RelativePath, t.Files.Count)
{
    readonly Stopwatch _clock = Stopwatch.StartNew();
    long _lastBytes;
    double _lastSeconds, _speed; // bytes per second, smoothed
    double? _startedAt;
    string? _average; // " · 11 MB/s" once done (speed shows on both apps)

    public Transfer Transfer { get; } = t;
    public override DateTimeOffset When => Transfer.CreatedAt;
    public override bool Failed => Transfer.State == TransferState.Failed;

    public override IReadOnlyList<(string? Local, string Relative)> Files() =>
        Transfer.Files.Select(f => (Incoming ? f.SavedPath : f.SourcePath, f.Info.RelativePath)).ToList();

    public void Tick()
    {
        var t = Transfer;
        var now = _clock.Elapsed.TotalSeconds;
        if (t.State == TransferState.Transferring) _startedAt ??= now;
        if (now - _lastSeconds >= 0.5)
        {
            var instant = (t.DoneBytes - _lastBytes) / (now - _lastSeconds);
            _speed = _speed == 0 ? instant : _speed * 0.7 + instant * 0.3;
            _lastBytes = t.DoneBytes;
            _lastSeconds = now;
        }
        var fraction = t.TotalBytes == 0 ? (t.State == TransferState.Done ? 1 : 0) : (double)t.DoneBytes / t.TotalBytes;

        switch (t.State)
        {
            case TransferState.Waiting:
                State = RowState.Waiting;
                Status = Text.Get(Incoming ? "Transfer.Starting" : "Transfer.WaitingPhone");
                break;
            case TransferState.Transferring:
                State = RowState.Running;
                Progress = fraction;
                PercentText = $"{(int)(fraction * 100)}%";
                Status = Text.Format(Incoming ? "Transfer.Receiving" : "Transfer.Sending", Speed(), TimeLeft(t));
                break;
            case TransferState.Done:
                if (State != RowState.Done) JustDone = true;
                _average ??= now - (_startedAt ?? 0) is var secs and > 0.05 ? $" · {Size((long)(t.TotalBytes / secs))}/s" : "";
                State = RowState.Done;
                Progress = 1;
                Status = Text.Format(Incoming ? "Transfer.Received" : "Transfer.Sent", Size(t.TotalBytes)) + _average;
                break;
            default:
                SetEnded(t.State, t.ErrorCode);
                break;
        }
    }

    string Speed() => _speed > 0 ? Size((long)_speed) + "/s" : "…";

    string TimeLeft(Transfer t)
    {
        if (_speed < 1) return "…";
        var s = (t.TotalBytes - t.DoneBytes) / _speed;
        return s < 60 ? Text.Format("Transfer.Seconds", Math.Ceiling(s)) : Text.Format("Transfer.Minutes", Math.Ceiling(s / 60));
    }
}

/// <summary>A finished transfer from the history table.</summary>
public sealed class HistoryRowViewModel : FileRowViewModel
{
    readonly AppServices _s;

    public HistoryRowViewModel(RowActions actions, AppServices s, HistoryEntry e)
        : base(actions, e.Id, e.Direction == TransferDirection.Incoming, e.FirstPath, e.FileCount)
    {
        _s = s;
        Entry = e;
        if (e.State == TransferState.Done)
        {
            State = RowState.Done;
            Progress = 1;
            Status = Text.Format(Incoming ? "Transfer.Received" : "Transfer.Sent", Size(e.TotalBytes));
        }
        else SetEnded(e.State, e.ErrorCode);
    }

    public HistoryEntry Entry { get; }
    public override DateTimeOffset When => Entry.FinishedAt;
    public override bool Failed => Entry.State != TransferState.Done;

    public override IReadOnlyList<(string? Local, string Relative)> Files() =>
        _s.History.Files(Entry.Id).Select(f => (f.LocalPath, f.RelativePath)).ToList();
}

/// <summary>"Today", "Yesterday" or a date above a group of history rows.</summary>
public sealed record DayHeader(string Label);
