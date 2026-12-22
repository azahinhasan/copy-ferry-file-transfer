using CopyFerry.App.Strings;
using CopyFerry.App.Themes;
using System.Windows;

namespace CopyFerry.App.Views;

/// <summary>A MessageBox in the app's theme.</summary>
public partial class MessageDialog : Window
{
    MessageDialog(string title, string message, string ok, string? cancel)
    {
        InitializeComponent();
        Heading.Text = title;
        Body.Text = message;
        OkButton.Content = ok;
        if (cancel == null)
        {
            CancelButton.Visibility = Visibility.Collapsed;
            OkButton.IsDefault = OkButton.IsCancel = true;
        }
        else CancelButton.Content = cancel; // Enter does nothing here: a destructive confirm needs a click.
        var owner = Application.Current?.MainWindow;
        if (owner is { IsVisible: true } && owner != this) Owner = owner;
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    /// <summary>OK / Cancel. True only when the confirm button was clicked.</summary>
    public static bool Confirm(string title, string message, string ok) =>
        new MessageDialog(title, message, ok, Text.Get("Common.Cancel")).ShowDialog() == true;

    public static void Inform(string title, string message) =>
        new MessageDialog(title, message, Text.Get("Common.OK"), null).ShowDialog();
}
