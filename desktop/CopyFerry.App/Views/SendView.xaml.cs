using CopyFerry.App.Strings;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace CopyFerry.App.Views;

public partial class SendView : UserControl
{
    public SendView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    /// <summary>84 px, smaller in a narrow window (the prototype's clamp(50px, 9.5cqi, 88px)).</summary>
    void Fit(double width)
    {
        var size = Math.Clamp(width * 0.095, 50, 84);
        First.FontSize = size;
        Word.FontSize = size;
    }

    void OpenChoices(object sender, RoutedEventArgs e)
    {
        More.ContextMenu.PlacementTarget = More;
        More.ContextMenu.Placement = PlacementMode.Bottom;
        More.ContextMenu.IsOpen = true;
    }
}

/// <summary>The headline, read once as "Send anything" (REDESIGN section 9).</summary>
public sealed class Headline : StackPanel
{
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    sealed class Peer(Headline owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetNameCore() => Text.Get("Send.Spoken");
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override List<AutomationPeer>? GetChildrenCore() => null;
        protected override AutomationHeadingLevel GetHeadingLevelCore() => AutomationHeadingLevel.Level1;
    }
}
