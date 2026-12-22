using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.Core.Protocol;
using CopyFerry.Core.Transfers;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace CopyFerry.App.ViewModels;

/// <summary>D-01 Home, send / D-02 No device paired / D-03 Dragging files over. Picking or dropping sends at once.</summary>
public sealed partial class SendViewModel : PageViewModel
{
    readonly AppServices _s;
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) }; // at most 4 updates a second

    public SendViewModel(AppServices s) : base("Nav.Send")
    {
        _s = s;
        _tick.Tick += (_, _) => { foreach (var i in Recent) i.Tick(); };
        _tick.Start();
        s.Transfers.Changed += () => Application.Current?.Dispatcher.BeginInvoke(Rebuild);
    }

    [ObservableProperty] public partial bool HasDevice { get; set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PickCommand), nameof(PickFolderCommand))]
    public partial bool CanSend { get; set; }
    [ObservableProperty] public partial bool IsDragOver { get; set; }

    public ObservableCollection<TransferItemViewModel> Recent { get; } = [];
    public bool HasRecent => Recent.Count > 0;

    /// <summary>The picker shortcuts on D-01: one per kind, each opening the right folder with the right filter.</summary>
    public static IReadOnlyList<PickKind> Kinds { get; } =
    [
        new("Photos", "Send.Photos", "*.jpg;*.jpeg;*.png;*.gif;*.webp;*.heic;*.bmp;*.tif;*.tiff", Environment.SpecialFolder.MyPictures),
        new("Videos", "Send.Videos", "*.mp4;*.mov;*.mkv;*.webm;*.avi;*.wmv;*.m4v", Environment.SpecialFolder.MyVideos),
        new("Documents", "Send.Documents", "*.pdf;*.doc;*.docx;*.xls;*.xlsx;*.ppt;*.pptx;*.txt;*.rtf;*.csv;*.odt;*.ods;*.odp;*.md;*.epub", Environment.SpecialFolder.MyDocuments),
        new("Audio", "Send.Audio", "*.mp3;*.m4a;*.wav;*.ogg;*.flac;*.aac;*.wma", Environment.SpecialFolder.MyMusic),
    ];

    /// <summary>"All" or one of <see cref="Kinds"/>.</summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    void Pick(string? kind)
    {
        var k = Kinds.FirstOrDefault(x => x.Id == kind);
        var filters = new[] { $"{Text.Get("Send.AllFiles")}|*.*" }.Concat(Kinds.Select(x => $"{x.Label}|{x.Pattern}"));
        var dialog = new OpenFileDialog
        {
            Multiselect = true,
            Filter = string.Join("|", filters),
            FilterIndex = k == null ? 1 : Kinds.ToList().IndexOf(k) + 2,
            Title = k?.Label ?? Text.Get("Send.Button"),
        };
        if (k != null) dialog.InitialDirectory = Environment.GetFolderPath(k.Folder);
        if (dialog.ShowDialog() == true) Send(dialog.FileNames);
    }

    [RelayCommand(CanExecute = nameof(CanSend))]
    void PickFolder()
    {
        var dialog = new OpenFolderDialog { Multiselect = true, Title = Text.Get("Send.Folder") };
        if (dialog.ShowDialog() == true) Send(dialog.FolderNames);
    }

    /// <summary>Files or folders from the picker or a drop (UC-05). No confirmation step.</summary>
    public void Send(IEnumerable<string> paths) => Start(id => _s.Transfers.CreateOutgoing(id, paths));

    /// <summary>History's Send again and Retry: the same files under the same names. False when nothing could start.</summary>
    public bool Send(IEnumerable<(string Path, string Relative)> files) => Start(id => _s.Transfers.CreateOutgoing(id, files));

    bool Start(Func<string, Transfer?> create)
    {
        // shortcut: sends to the first connected phone; the device picker for 2 or more (M-07/UC-18) arrives in M7.
        if (_s.Connected.FirstOrDefault() is not { } device) return false;
        if (create(device.Id) is not { } t) return false;
        _ = OfferAsync(t);
        return true;
    }

    async Task OfferAsync(Transfer t)
    {
        if (!await _s.Hub.SendAsync(t.DeviceId, Envelope.Create(MessageTypes.TransferOffer, TransferManager.OfferOf(t))))
            _s.Transfers.RemoteEnded(t.DeviceId, t.Id, false, "CONNECTION_LOST");
    }

    [RelayCommand]
    void Cancel(TransferItemViewModel item) => _s.Transfers.Cancel(item.Transfer.Id);

    [RelayCommand]
    static void Open(TransferItemViewModel item)
    {
        if (item.OpenPath is { } p) WindowsShell.Open(p);
    }

    [RelayCommand]
    static void ShowInFolder(TransferItemViewModel item)
    {
        if (item.FirstSavedFile is { } f) WindowsShell.ShowInFolder(f);
    }

    [RelayCommand]
    void ClearFinished() => _s.Transfers.ClearFinished();

    [RelayCommand]
    void OpenSaveFolder()
    {
        Directory.CreateDirectory(_s.Transfers.SaveRoot);
        WindowsShell.Open(_s.Transfers.SaveRoot);
    }

    void Rebuild()
    {
        var known = Recent.ToDictionary(i => i.Transfer.Id);
        var items = _s.Transfers.All.Take(50).Select(t => known.GetValueOrDefault(t.Id) ?? new TransferItemViewModel(t)).ToList();
        Recent.Clear();
        foreach (var i in items) { i.Tick(); Recent.Add(i); }
        OnPropertyChanged(nameof(HasRecent));
    }
}

public sealed record PickKind(string Id, string LabelKey, string Pattern, Environment.SpecialFolder Folder)
{
    public string Label => Text.Get(LabelKey);
}
