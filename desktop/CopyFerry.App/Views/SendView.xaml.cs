using CopyFerry.App.ViewModels;
using System.Windows;

namespace CopyFerry.App.Views;

/// <summary>Drag and drop is view work; the view model only gets the dropped paths.</summary>
public partial class SendView
{
    public SendView() => InitializeComponent();

    SendViewModel? Vm => DataContext as SendViewModel;

    void OnDragOver(object sender, DragEventArgs e)
    {
        var ok = e.Data.GetDataPresent(DataFormats.FileDrop) && Vm?.CanSend == true;
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        if (Vm != null) Vm.IsDragOver = ok;
        e.Handled = true;
    }

    void OnDragLeave(object sender, DragEventArgs e)
    {
        if (Vm != null) Vm.IsDragOver = false;
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        if (Vm == null) return;
        Vm.IsDragOver = false;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && Vm.CanSend) Vm.Send(paths);
    }
}
