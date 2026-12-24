using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CopyFerry.App.Strings;
using System.Collections.ObjectModel;

namespace CopyFerry.App.ViewModels;

/// <summary>History (REDESIGN section 5): search, hide names, filters All/Sent/Received/Failed, grouped by day.</summary>
public sealed partial class HistoryViewModel : PageViewModel
{
    readonly AppServices _s;
    readonly RowActions _actions;
    bool _any;

    public HistoryViewModel(AppServices s, RowActions actions) : base("Nav.History", "history")
    {
        _s = s;
        _actions = actions;
        Filters = new[] { "All", "Sent", "Received", "Failed" }.Select(id => new Choice(id, Text.Get($"History.{id}"), _ => Apply())).ToList();
        Filters[0].IsSelected = true;
        s.History.Changed += () => RowActions.OnUi(Apply);
        s.Transfers.Changed += () => RowActions.OnUi(Apply);
        actions.Changed += Apply;
        Apply();
    }

    public IReadOnlyList<Choice> Filters { get; }
    /// <summary><see cref="DayHeader"/>s and <see cref="FileRowViewModel"/>s in one virtualized list.</summary>
    public ObservableCollection<object> Items { get; } = [];

    [ObservableProperty] public partial string Search { get; set; } = "";

    public bool IsEmpty => Items.Count == 0;
    /// <summary>Nothing stored at all, or nothing matching the filter and search.</summary>
    public string EmptyTitle => Text.Get(_any ? "History.EmptyTitle" : "History.NoneTitle");
    public string EmptyHint => Text.Get(_any ? "History.EmptyHint" : "History.NoneHint");

    /// <summary>The trash button: every row at once instead of one by one.</summary>
    [RelayCommand]
    Task ClearAll() => RowActions.ConfirmClearAll(_s);

    partial void OnSearchChanged(string value) => Apply();

    /// <summary>Also called when the page is shown, so "Today" stays right after midnight.</summary>
    public void Apply()
    {
        var filter = Filters.FirstOrDefault(f => f.IsSelected)?.Id ?? "All";
        var search = Search.Trim();
        var rows = _actions.Rows();
        _any = rows.Count > 0;
        var list = new List<object>();
        string? day = null;
        foreach (var r in rows)
        {
            var keep = filter switch
            {
                "Sent" => !r.Incoming && r.IsDone,
                "Received" => r.Incoming && r.IsDone,
                "Failed" => r.IsProblem,
                _ => true,
            };
            if (!keep || (search.Length > 0 && !r.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase))) continue;
            var label = DayLabel(r.When);
            if (label != day) list.Add(new DayHeader(day = label));
            list.Add(r);
        }
        SendViewModel.Sync(Items, list);
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyHint));
    }

    static string DayLabel(DateTimeOffset at)
    {
        var day = at.ToLocalTime().Date;
        if (day == DateTime.Today) return Text.Get("History.Today");
        if (day == DateTime.Today.AddDays(-1)) return Text.Get("History.Yesterday");
        return day.ToString(day.Year == DateTime.Today.Year ? "d MMMM" : "d MMMM yyyy");
    }
}

/// <summary>One option of a segmented choice: history filters, theme, accept files.</summary>
public sealed partial class Choice(string id, string label, Action<string> chosen) : ObservableObject
{
    public string Id { get; } = id;
    public string Label { get; } = label;

    [ObservableProperty] public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value)
    {
        if (value) chosen(Id);
    }
}
