using CopyFerry.App.ViewModels;
using System.Windows;

namespace CopyFerry.App.Views;

public partial class HistoryView
{
    public HistoryView() => InitializeComponent();

    // Dates like "Today" are worked out on load; refresh them each time the page is opened.
    void OnShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && DataContext is HistoryViewModel vm) vm.Reload();
    }
}
