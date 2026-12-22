using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace CopyFerry.App.Views;

public partial class Rows : ResourceDictionary
{
    public Rows() => InitializeComponent();

    /// <summary>The ⋮ button opens its menu below itself (also from the keyboard).</summary>
    void OpenMenu(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } b) return;
        menu.PlacementTarget = b;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
