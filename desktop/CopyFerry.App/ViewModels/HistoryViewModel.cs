using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.Core.Storage;
using CopyFerry.Core.Transfers;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;

namespace CopyFerry.App.ViewModels;

/// <summary>D-07 History: filter All, Sent, Received, Failed; search by name (UC-17).</summary>
public sealed partial class HistoryViewModel : PageViewModel
{
    readonly AppServices _s;
    readonly SendViewModel _send;
    readonly Action _showSend;
    IReadOnlyList<HistoryEntry> _all = [];
    string _filter = "All";

    public HistoryViewModel(AppServices s, SendViewModel send, Action showSend) : base("Nav.History")
    {
        _s = s;
        _send = send;
        _showSend = showSend;
        Filters = new[] { "All", "Sent", "Received", "Failed" }.Select(id => new HistoryFilter(id, Select)).ToList();
        Filters[0].IsSelected = true;
        s.History.Changed += () => Application.Current?.Dispatcher.BeginInvoke(Reload);
        Reload();
    }

    public IReadOnlyList<HistoryFilter> Filters { get; }
    public ObservableCollection<HistoryItemViewModel> Items { get; } = [];

    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial string? Message { get; set; }

    /// <summary>Nothing stored at all, or nothing matching the filter and search.</summary>
    public string? EmptyText => Items.Count > 0 ? null : Text.Get(_all.Count == 0 ? "History.Empty" : "History.NoMatch");

    partial void OnSearchChanged(string value) => Apply();

    /// <summary>Also called when the page is shown, so "Today" stays right after midnight.</summary>
    public void Reload()
    {
        _all = _s.History.List();
        Apply();
    }

    void Select(string filter)
    {
        _filter = filter;
        Apply();
    }

    void Apply()
    {
        var filter = _filter;
        var search = Search.Trim();
        Items.Clear();
        foreach (var e in _all)
        {
            var keep = filter switch
            {
                "Sent" => e.Direction == TransferDirection.Outgoing && e.State == TransferState.Done,
                "Received" => e.Direction == TransferDirection.Incoming && e.State == TransferState.Done,
                "Failed" => e.State == TransferState.Failed,
                _ => true,
            };
            var item = new HistoryItemViewModel(e);
            if (keep && (search.Length == 0 || item.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)))
                Items.Add(item);
        }
        OnPropertyChanged(nameof(EmptyText));
    }

    [RelayCommand]
    void Open(HistoryItemViewModel item)
    {
        var saved = _s.History.Files(item.Entry.Id).Select(f => f.LocalPath).FirstOrDefault(File.Exists);
        if (saved == null) { Message = Text.Get("History.Missing"); return; }
        Message = null;
        // A single file opens itself; several open their folder.
        WindowsShell.Open(item.Entry.FileCount == 1 ? saved : Path.GetDirectoryName(saved)!);
    }

    [RelayCommand]
    void ShowInFolder(HistoryItemViewModel item)
    {
        var saved = _s.History.Files(item.Entry.Id).Select(f => f.LocalPath).FirstOrDefault(File.Exists);
        if (saved == null) { Message = Text.Get("History.Missing"); return; }
        Message = null;
        WindowsShell.ShowInFolder(saved);
    }

    /// <summary>Send again and Retry: the same files under the same names, to the connected phone.</summary>
    [RelayCommand]
    void SendAgain(HistoryItemViewModel item)
    {
        if (_s.Connected.Count == 0) { Message = Text.Get("Clip.NotConnected"); return; }
        var files = _s.History.Files(item.Entry.Id).Where(f => f.LocalPath != null).Select(f => (f.LocalPath!, f.RelativePath));
        if (!_send.Send(files)) { Message = Text.Get("History.MissingAll"); return; }
        Message = null;
        _showSend(); // progress shows on the Send page
    }

    [RelayCommand]
    void Remove(HistoryItemViewModel item) => _s.History.Delete(item.Entry.Id);
}

/// <summary>One of All, Sent, Received, Failed.</summary>
public sealed partial class HistoryFilter(string id, Action<string> chosen) : ObservableObject
{
    public string Id { get; } = id;
    public string Label => Text.Get($"History.{Id}");

    [ObservableProperty] public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value)
    {
        if (value) chosen(Id);
    }
}

/// <summary>"project-report.pdf · Received · 2.4 MB · Today".</summary>
public sealed class HistoryItemViewModel(HistoryEntry e)
{
    public HistoryEntry Entry { get; } = e;
    bool Incoming => Entry.Direction == TransferDirection.Incoming;

    public string Name { get; } = e.FileCount <= 1
        ? Path.GetFileName(e.FirstPath)
        : Text.Format("Transfer.Files", e.FirstPath.Split('/')[0], e.FileCount);

    public bool IsFailed => Entry.State == TransferState.Failed;
    public bool CanOpen => Incoming && Entry.State == TransferState.Done;
    public bool CanSendAgain => !Incoming && Entry.State == TransferState.Done;
    public bool CanRetry => !Incoming && Entry.State is TransferState.Failed or TransferState.Cancelled;

    public string Status
    {
        get
        {
            var what = Entry.State switch
            {
                TransferState.Done => Text.Format(Incoming ? "Transfer.Received" : "Transfer.Sent", TransferItemViewModel.Size(Entry.TotalBytes)),
                TransferState.Cancelled => Text.Get("Transfer.Cancelled"),
                _ => Text.Format("Transfer.Failed", TransferItemViewModel.ErrorText(Entry.ErrorCode)),
            };
            return $"{what} · {When(Entry.FinishedAt)}";
        }
    }

    static string When(DateTimeOffset at)
    {
        var day = at.ToLocalTime().Date;
        if (day == DateTime.Today) return Text.Get("History.Today");
        if (day == DateTime.Today.AddDays(-1)) return Text.Get("History.Yesterday");
        return day.ToString(day.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy");
    }
}
