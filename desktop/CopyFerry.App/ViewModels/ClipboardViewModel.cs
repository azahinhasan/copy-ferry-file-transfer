using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.Core.Clipboard;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;

namespace CopyFerry.App.ViewModels;

/// <summary>D-06 Clipboard. Newest first. Pause stops sync without changing settings.</summary>
public sealed partial class ClipboardViewModel : PageViewModel
{
    readonly AppServices _s;
    readonly DispatcherTimer _ages = new() { Interval = TimeSpan.FromSeconds(30) };

    public ClipboardViewModel(AppServices s) : base("Nav.Clipboard")
    {
        _s = s;
        s.Clipboard.Changed += () => Application.Current?.Dispatcher.BeginInvoke(Refresh);
        _ages.Tick += (_, _) => Refresh(); // "2 min" keeps counting
        _ages.Start();
        Refresh();
    }

    public ObservableCollection<ClipboardRow> Items { get; } = [];
    public bool IsEmpty => Items.Count == 0;

    [ObservableProperty] public partial string? Message { get; set; }

    public bool Paused
    {
        get => _s.Clipboard.Paused;
        set
        {
            _s.Clipboard.Paused = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PauseLabel));
        }
    }

    public string PauseLabel => Text.Get(Paused ? "Clip.Resume" : "Clip.Pause");

    [RelayCommand]
    void TogglePause() => Paused = !Paused;

    /// <summary>"Send current clipboard": also works while paused, and resends the same text if asked.</summary>
    [RelayCommand]
    void SendCurrent()
    {
        if (_s.Connected.Count == 0) { Message = Text.Get("Clip.NotConnected"); return; } // offline: never queued (SPEC section 10)
        var text = ClipboardMonitor.ReadText();
        if (_s.Clipboard.OnLocalCopy(text, manual: true) is not { } data) { Message = Text.Get("Clip.NothingToSend"); return; }
        App.Broadcast(_s, data);
        Message = Text.Get("Clip.Sent");
    }

    [RelayCommand]
    void Copy(ClipboardRow row)
    {
        _s.Clipboard.Applying(row.Item.Text);
        ClipboardMonitor.SetText(row.Item.Text);
        Message = Text.Get("Clip.Copied");
    }

    [RelayCommand]
    void Delete(ClipboardRow row) => _s.Clipboard.Delete(row.Item.Id);

    void Refresh()
    {
        Items.Clear();
        foreach (var i in _s.Clipboard.Items) Items.Add(new ClipboardRow(i));
        OnPropertyChanged(nameof(IsEmpty));
    }
}

public sealed record ClipboardRow(ClipboardItem Item)
{
    /// <summary>Long text is cut for the list; Copy still copies all of it.</summary>
    public string Preview => Item.Text.Length > 300 ? Item.Text[..300] + "…" : Item.Text;

    public string Detail
    {
        get
        {
            var age = DateTimeOffset.Now - Item.At;
            var when = age.TotalMinutes < 1 ? Text.Get("Clip.JustNow")
                : age.TotalHours < 1 ? Text.Format("Clip.Minutes", (int)age.TotalMinutes)
                : Text.Format("Clip.Hours", (int)age.TotalHours);
            return Text.Format(Item.FromPhone ? "Clip.FromPhone" : "Clip.FromPc", when);
        }
    }
}
