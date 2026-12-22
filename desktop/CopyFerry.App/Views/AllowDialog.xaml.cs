using CopyFerry.App.Strings;
using CopyFerry.App.Themes;
using System.Windows;

namespace CopyFerry.App.Views;

public partial class AllowDialog : Window
{
    public AllowDialog(string deviceName)
    {
        InitializeComponent();
        Heading.Text = Text.Format("Allow.Title", deviceName);
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    void Allow_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
