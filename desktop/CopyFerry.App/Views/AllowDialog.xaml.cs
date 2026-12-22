using CopyFerry.App.Strings;
using CopyFerry.App.Themes;
using CopyFerry.Core.Pairing;
using System.Windows.Automation;
using System.Windows;

namespace CopyFerry.App.Views;

public partial class AllowDialog : Window
{
    /// <param name="code">Manual pairing only: the 6 digits the phone also shows.</param>
    public AllowDialog(string deviceName, string? code = null)
    {
        InitializeComponent();
        Heading.Text = Text.Format("Allow.Title", deviceName);
        if (code != null)
        {
            CodeText.Text = PairingCode.Display(code);
            AutomationProperties.SetName(CodeText, code);
            CodePanel.Visibility = Visibility.Visible;
        }
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    void Allow_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
