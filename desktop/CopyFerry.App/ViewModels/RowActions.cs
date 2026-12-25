using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.Core.Protocol;
using CopyFerry.Core.Storage;
using CopyFerry.Core.Transfers;
using System.IO;
using System.Windows.Threading;

namespace CopyFerry.App.ViewModels;

/// <summary>
/// What file rows do, shared by Send's Recent list and History. Removing waits about 4 s so Undo can bring the
/// row back; only then is it deleted (REDESIGN section 6).
/// </summary>
public sealed class RowActions(AppServices s)
{
    readonly HashSet<string> _hidden = [];
    readonly Dictionary<string, FileRowViewModel> _rows = [];
    bool _started;

    /// <summary>Rows were hidden or brought back: lists rebuild.</summary>
    public event Action? Changed;
    /// <summary>A send started from a row (retry, send again): Send shows its progress.</summary>
    public event Action? Sent;

    public bool IsHidden(string id) => _hidden.Contains(id);

    /// <summary>The active phone changed: Send's Recent and History rebuild for it.</summary>
    public void Refilter() => Changed?.Invoke();

    /// <summary>
    /// Every row, newest first: this session's transfers, then history. Rows keep their identity between calls,
    /// so Send and History share them and an animation never plays twice.
    /// </summary>
    public IReadOnlyList<FileRowViewModel> Rows()
    {
        // Only the active phone's rows: what was sent to it or came from it.
        var active = s.Active?.Id;
        var live = s.Transfers.All.ToList();
        var liveIds = live.Select(t => t.Id).ToHashSet();
        var list = live.Where(t => t.DeviceId == active).Select(t => Row(t.Id, () => NewLive(t)))
            .Concat(s.History.List().Where(e => !liveIds.Contains(e.Id) && e.DeviceId == active).Select(e => Row(e.Id, () => new HistoryRowViewModel(this, s, e))))
            .ToList();
        foreach (var gone in _rows.Keys.Except(list.Select(r => r.Id)).ToList()) _rows.Remove(gone);
        _started = true;
        return list.Where(r => !_hidden.Contains(r.Id)).ToList();
    }

    /// <summary>Progress, speed and time left: four times a second while anything runs.</summary>
    public void Tick()
    {
        foreach (var r in _rows.Values.OfType<LiveRowViewModel>()) r.Tick();
    }

    FileRowViewModel Row(string id, Func<FileRowViewModel> create) =>
        _rows.TryGetValue(id, out var row) ? row : _rows[id] = create();

    LiveRowViewModel NewLive(Transfer t)
    {
        var row = new LiveRowViewModel(this, t) { Fresh = _started };
        row.Tick();
        if (_started && row.Incoming) Ui.FlyIn(row.Kind);
        return row;
    }

    public void Main(FileRowViewModel row)
    {
        switch (row.State)
        {
            case RowState.Running or RowState.Waiting:
                Ui.Toast(Text.Get("Transfer.StillRunning"));
                break;
            case RowState.Problem when !row.Incoming:
                SendAgain(row);
                break;
            case RowState.Problem:
                Ui.Toast(row.Problem ?? Text.Get("Transfer.Failed"));
                break;
            default:
                Open(row);
                break;
        }
    }

    /// <summary>A single file opens itself; several open their folder.</summary>
    void Open(FileRowViewModel row)
    {
        var files = row.Files();
        var first = files.Select(f => f.Local).FirstOrDefault(File.Exists);
        if (first == null) { Ui.Toast(Text.Get("Transfer.Missing")); return; }
        WindowsShell.Open(files.Count == 1 ? first : Path.GetDirectoryName(first)!);
    }

    public void ShowInFolder(FileRowViewModel row)
    {
        if (row.Files().Select(f => f.Local).FirstOrDefault(File.Exists) is { } f) WindowsShell.ShowInFolder(f);
        else Ui.Toast(Text.Get("Transfer.Missing"));
    }

    /// <summary>Send again and retry: the same files under the same names, to the connected phone.</summary>
    public void SendAgain(FileRowViewModel row)
    {
        if (s.Target == null) { Ui.Toast(Text.Get("Clip.NotConnected")); return; }
        var files = row.Files().Where(f => f.Local != null && File.Exists(f.Local)).Select(f => (f.Local!, f.Relative)).ToList();
        if (files.Count == 0 || !Send(files, row.Kind)) { Ui.Toast(Text.Get("Transfer.MissingAll")); return; }
        // A failed attempt makes way for the new one instead of listing both.
        if (row.Failed) Forget(row.Id);
        Sent?.Invoke();
    }

    public void Cancel(FileRowViewModel row)
    {
        if (s.Transfers.Cancel(row.Id) != null) Ui.Toast(Text.Get("Transfer.CancelledToast"));
    }

    public void Remove(FileRowViewModel row)
    {
        _hidden.Add(row.Id);
        Changed?.Invoke();
        Ui.Toast(Text.Get("Transfer.Removed"), Text.Get("Common.Undo"), () =>
        {
            _hidden.Remove(row.Id);
            Changed?.Invoke();
        }, onExpired: () =>
        {
            if (_hidden.Remove(row.Id)) Forget(row.Id);
        });
    }

    void Forget(string id)
    {
        s.History.Delete(id);
        s.Transfers.Forget(id);
    }

    /// <summary>Asks first (SPEC section 14), then clears every row that is not still moving. Files on disk are not touched.</summary>
    public static async Task ConfirmClearAll(AppServices s)
    {
        if (!await Ui.Confirm(Text.Get("Settings.ClearTitle"), Text.Get("Settings.ClearBody"), Text.Get("Settings.ClearConfirm"), Text.Get("Settings.ClearKeep")))
            return;
        s.History.Clear();
        s.Transfers.ClearFinished();
        Ui.Toast(Text.Get("Settings.Cleared"));
    }

    // ---- Sending (Send page, drops, rows) ----

    /// <summary>Each picked or dropped file (or folder) is its own transfer, so each gets its own row and place in the queue.</summary>
    public bool Send(IEnumerable<string> paths) => Start(id => paths.Select(p => s.Transfers.CreateOutgoing(id, [p])));

    public bool Send(IEnumerable<(string Path, string Relative)> files, string kind) => Start(id => [s.Transfers.CreateOutgoing(id, files)], kind);

    bool Start(Func<string, IEnumerable<Transfer?>> create, string? kind = null)
    {
        // The active device (picked on the sidebar chip), only while it is connected.
        if (s.Target is not { } device) return false;
        var list = create(device.Id).OfType<Transfer>().ToList();
        if (list.Count == 0) return false;
        Ui.FlyOut(kind ?? FileRowViewModel.KindOf(list[0].Files[0].Info.RelativePath, list.Sum(t => t.Files.Count)));
        _queue.AddRange(list);
        Pump();
        return true;
    }

    // Sends wait here, in order, until fewer than Files at once (Settings) are offered or moving.
    readonly List<Transfer> _queue = [];
    bool _pumping;

    void Pump()
    {
        if (!_pumping)
        {
            _pumping = true;
            s.Transfers.Changed += () => OnUi(Pump);
            Prefs.StaticPropertyChanged += (_, e) => { if (e.PropertyName == nameof(Prefs.FilesAtOnce)) Pump(); };
        }
        _queue.RemoveAll(t => !t.IsActive); // cancelled or failed while waiting
        var moving = s.Transfers.All.Count(t => t.Direction == TransferDirection.Outgoing && t.IsActive && !_queue.Contains(t));
        for (; moving < Prefs.FilesAtOnce && _queue.Count > 0; moving++)
        {
            var t = _queue[0];
            _queue.RemoveAt(0);
            _ = OfferAsync(t);
        }
    }

    async Task OfferAsync(Transfer t)
    {
        if (!await s.Hub.SendAsync(t.DeviceId, Envelope.Create(MessageTypes.TransferOffer, TransferManager.OfferOf(t))))
            s.Transfers.RemoteEnded(t.DeviceId, t.Id, false, "CONNECTION_LOST");
    }

    public static void OnUi(Action a) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(a, DispatcherPriority.Normal);
}
