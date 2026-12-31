using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Windows;

namespace CopyFerry.App.ViewModels;

/// <summary>
/// Send (REDESIGN section 5): "Send anything." headline, Choose files, Send clipboard, and the five newest rows.
/// Picking or dropping sends at once through the system picker.
/// </summary>
public sealed partial class SendViewModel : PageViewModel
{
    public const int RecentCount = 5;

    readonly AppServices _s;
    readonly RowActions _actions;

    public SendViewModel(AppServices s, RowActions actions, ChipViewModel chip) : base("Nav.Send", "send")
    {
        _s = s;
        _actions = actions;
        Chip = chip;
        s.Transfers.Changed += () => RowActions.OnUi(Rebuild);
        s.History.Changed += () => RowActions.OnUi(Rebuild);
        actions.Changed += Rebuild;
        Rebuild();
    }

    public ChipViewModel Chip { get; }
    public ObservableCollection<FileRowViewModel> Recent { get; } = [];
    public bool HasRecent => Recent.Count > 0;

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PickCommand), nameof(PickFolderCommand), nameof(SendClipboardCommand), nameof(SendReadyCommand))]
    [NotifyPropertyChangedFor(nameof(Hint), nameof(CanReconnect))]
    public partial bool CanSend { get; set; }

    /// <summary>"or drop files anywhere", or why sending is off.</summary>
    public string Hint => Text.Get(CanSend ? "Send.DropHint" : Chip.HasDevice ? "Send.Offline" : "Send.NoDevice");

    public void RefreshHint()
    {
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(CanReconnect));
    }

    /// <summary>A phone is paired but shows offline: offer Reconnect.</summary>
    public bool CanReconnect => Chip.HasDevice && !CanSend;

    /// <summary>The PC cannot dial the phone, so it announces itself on the LAN and a phone that is retrying connects at once.</summary>
    [RelayCommand]
    void Reconnect()
    {
        _s.Discovery?.Announce();
        Ui.Toast(Text.Get("Send.Reconnecting"));
    }

    [RelayCommand(CanExecute = nameof(CanSend))]
    void Pick()
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = Text.Get("Send.Choose") };
        if (dialog.ShowDialog() == true) Send(dialog.FileNames);
    }

    [RelayCommand(CanExecute = nameof(CanSend))]
    void PickFolder()
    {
        var dialog = new OpenFolderDialog { Multiselect = true, Title = Text.Get("Send.ChooseFolder") };
        if (dialog.ShowDialog() == true) Send(dialog.FolderNames);
    }

    /// <summary>Files or folders from the picker or a drop: sent at once, or added to Ready to send (Settings, After adding files).</summary>
    public void Send(IEnumerable<string> paths)
    {
        if (!Prefs.ReviewFirst) SendNow(paths);
        else Hold(paths);
    }

    /// <summary>Adds to Ready to send without sending.</summary>
    public void Hold(IEnumerable<string> paths)
    {
        foreach (var p in paths)
            if (!Ready.Any(r => r.Path == p)) Ready.Add(new ReadyFile(p));
        ReadyChanged();
    }

    public bool SendNow(IEnumerable<string> paths)
    {
        if (_actions.Send(paths)) return true;
        Ui.Toast(Text.Get(_s.Target == null ? "Clip.NotConnected" : "Transfer.MissingAll"));
        return false;
    }

    // ---- Ready to send ----

    public ObservableCollection<ReadyFile> Ready { get; } = [];
    public bool HasReady => Ready.Count > 0;
    public string SendReadyLabel => Ready.Count == 1 ? Text.Get("Send.ReadyOne") : Text.Format("Send.ReadyMany", Ready.Count);

    /// <summary>The list stays when sending fails, so nothing picked is lost.</summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    void SendReady()
    {
        if (!SendNow(Ready.Select(r => r.Path).ToList())) return;
        Ready.Clear();
        ReadyChanged();
    }

    [RelayCommand]
    void RemoveReady(ReadyFile file)
    {
        Ready.Remove(file);
        ReadyChanged();
    }

    [RelayCommand]
    void ClearReady()
    {
        Ready.Clear();
        ReadyChanged();
    }

    void ReadyChanged()
    {
        OnPropertyChanged(nameof(HasReady));
        OnPropertyChanged(nameof(SendReadyLabel));
    }

    /// <summary>Sends this PC's clipboard now (also while sync is paused).</summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    void SendClipboard() => ClipboardViewModel.SendText(_s, ClipboardMonitor.ReadText(), Chip.Name);

    void Rebuild()
    {
        Sync(Recent, _actions.Rows().Take(RecentCount).ToList());
        OnPropertyChanged(nameof(HasRecent));
    }

    /// <summary>Moves, inserts and removes instead of resetting, so rows that stay are not rebuilt (and do not flash).</summary>
    public static void Sync<T>(ObservableCollection<T> target, IReadOnlyList<T> list)
    {
        for (var i = 0; i < list.Count; i++)
        {
            var at = target.IndexOf(list[i]);
            if (at == i) continue;
            if (at >= 0) target.Move(at, i);
            else target.Insert(i, list[i]);
        }
        while (target.Count > list.Count) target.RemoveAt(target.Count - 1);
    }
}

/// <summary>A picked or dropped file or folder waiting for Send.</summary>
public sealed record ReadyFile(string Path)
{
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/'));
    public string Kind => FileRowViewModel.KindOf(Path, System.IO.Directory.Exists(Path) ? 2 : 1);
}
