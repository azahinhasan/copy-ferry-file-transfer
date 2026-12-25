using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.Core.Clipboard;
using CopyFerry.Core.Protocol;
using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;

namespace CopyFerry.App.ViewModels;

/// <summary>
/// Clipboard (REDESIGN section 5): a field to send any text, the Sync switch, then Pinned and Recent.
/// Clicking a clip copies it. Delete waits about 4 s so Undo can bring it back.
/// </summary>
public sealed partial class ClipboardViewModel : PageViewModel
{
    readonly AppServices _s;
    readonly ChipViewModel _chip;
    readonly HashSet<string> _hidden = [];
    readonly Dictionary<string, ClipRow> _rows = [];
    readonly DispatcherTimer _ages = new() { Interval = TimeSpan.FromSeconds(30) };
    bool _started;

    public ClipboardViewModel(AppServices s, ChipViewModel chip) : base("Nav.Clipboard", "clip")
    {
        _s = s;
        _chip = chip;
        s.Clipboard.Changed += () => RowActions.OnUi(Refresh);
        _ages.Tick += (_, _) => { foreach (var r in _rows.Values) r.Refresh(); }; // "2 min ago" keeps counting
        _ages.Start();
        Refresh();
    }

    public ObservableCollection<ClipRow> Pinned { get; } = [];
    public ObservableCollection<ClipRow> Recent { get; } = [];
    public bool HasPinned => Pinned.Count > 0;
    public bool HasRecent => Recent.Count > 0;
    public bool IsEmpty => !HasPinned && !HasRecent;

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SendCommand))] public partial string Field { get; set; } = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SendCommand))] public partial bool CanSend { get; set; }

    public bool Sync
    {
        get => !_s.Clipboard.Paused;
        set { _s.Clipboard.Paused = !value; OnPropertyChanged(); }
    }

    bool CanSendField => CanSend && Field.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSendField))]
    void Send()
    {
        if (SendText(_s, Field, _chip.Name)) Field = "";
    }

    /// <summary>Sends text now (also while sync is off). Never queued while offline (SPEC section 10).</summary>
    public static bool SendText(AppServices s, string? text, string device)
    {
        if (s.Target is not { } target) { Ui.Toast(Text.Get("Clip.NotConnected")); return false; }
        if (s.Clipboard.OnLocalCopy(text, manual: true, target.Id) is not { } data) { Ui.Toast(Text.Get("Clip.NothingToSend")); return false; }
        // Only the active device; automatic sync still reaches every connected one (App.Broadcast).
        _ = s.Hub.SendAsync(target.Id, Envelope.Create(MessageTypes.ClipboardPush, data));
        Ui.FlyOut("clip");
        Ui.Toast(Text.Format("Clip.Sent", device));
        return true;
    }

    void Copy(ClipRow row)
    {
        _s.Clipboard.Applying(row.Item.Text);
        if (ClipboardMonitor.SetText(row.Item.Text)) Ui.Toast(Text.Get("Clip.Copied"));
    }

    void Pin(ClipRow row) => _s.Clipboard.Pin(row.Item.Id, !row.Item.Pinned);

    void Delete(ClipRow row)
    {
        var id = row.Item.Id;
        _hidden.Add(id);
        Refresh();
        Ui.Toast(Text.Get("Clip.Deleted"), Text.Get("Common.Undo"), () =>
        {
            _hidden.Remove(id);
            Refresh();
        }, onExpired: () =>
        {
            if (_hidden.Remove(id)) _s.Clipboard.Delete(id);
        });
    }

    /// <summary>Only the active phone's clips (and automatic sync, which went to every phone). Also called when the active phone changes.</summary>
    public void Refresh()
    {
        var active = _s.Active?.Id;
        var items = _s.Clipboard.Items.Where(i => !_hidden.Contains(i.Id) && (i.DeviceId == null || i.DeviceId == active)).Select(Row).ToList();
        foreach (var gone in _rows.Keys.Except(items.Select(r => r.Item.Id)).ToList()) _rows.Remove(gone);
        SendViewModel.Sync(Pinned, items.Where(r => r.Item.Pinned).ToList());
        SendViewModel.Sync(Recent, items.Where(r => !r.Item.Pinned).ToList());
        _started = true;
        OnPropertyChanged(nameof(HasPinned));
        OnPropertyChanged(nameof(HasRecent));
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Same row object while the clip is unchanged; pinning makes a new one (it moves between lists).</summary>
    ClipRow Row(ClipboardItem item)
    {
        if (_rows.TryGetValue(item.Id, out var row) && row.Item == item) return row;
        row = new ClipRow(item, () => _chip.HasDevice ? _chip.Name : Text.Get("Clip.Phone"), Copy, Pin, Delete) { Fresh = _started && row == null };
        return _rows[item.Id] = row;
    }
}

/// <summary>One clip: link or clip icon, the text (cut for the list), where it came from and when.</summary>
public sealed partial class ClipRow : ObservableObject
{
    readonly Func<string> _phone;

    public ClipRow(ClipboardItem item, Func<string> phone, Action<ClipRow> copy, Action<ClipRow> pin, Action<ClipRow> delete)
    {
        Item = item;
        _phone = phone;
        CopyCommand = new RelayCommand(() => copy(this));
        PinCommand = new RelayCommand(() => pin(this));
        DeleteCommand = new RelayCommand(() => delete(this));
        Refresh();
    }

    public ClipboardItem Item { get; }
    public string Preview => Item.Text.Length > 300 ? Item.Text[..300].ReplaceLineEndings(" ") + "…" : Item.Text.ReplaceLineEndings(" ");
    public string Kind => Uri.TryCreate(Item.Text.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? "link" : "clip";
    public bool Pinned => Item.Pinned;
    public ICommand CopyCommand { get; }
    public ICommand PinCommand { get; }
    public ICommand DeleteCommand { get; }

    bool _fresh;
    /// <summary>Read once by the row template, like <see cref="FileRowViewModel.Fresh"/>.</summary>
    public bool Fresh { get { var f = _fresh; _fresh = false; return f; } set => _fresh = value; }

    [ObservableProperty] public partial string Detail { get; set; } = "";

    public void Refresh()
    {
        var age = DateTimeOffset.Now - Item.At;
        var when = age.TotalMinutes < 1 ? Text.Get("Clip.JustNow")
            : age.TotalHours < 1 ? Text.Format("Clip.Minutes", (int)age.TotalMinutes)
            : Text.Format("Clip.Hours", (int)age.TotalHours);
        Detail = Item.FromPhone ? Text.Format("Clip.FromPhone", _phone(), when) : Text.Format("Clip.FromPc", when);
    }
}
