using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace CopyFerry.App.Views;

/// <summary>Content for the in-window dialog (REDESIGN section 5): title, a line of text, then the actions.</summary>
public static class DialogContent
{
    public static FrameworkElement Confirm(string title, string body, string ok, string cancel) =>
        Build(title, [Line(body)], ok, cancel);

    /// <summary>Pairing: allow only when the phone shows the same six digits.</summary>
    public static FrameworkElement Allow(string name, string? code)
    {
        var parts = new List<UIElement> { Line(Text.Get("Allow.Body")) };
        if (code != null)
        {
            var digits = new TextBlock
            {
                Text = code.Length == 6 ? $"{code[..3]} {code[3..]}" : code,
                FontSize = 40, FontWeight = FontWeights.ExtraBold, Margin = new Thickness(0, 14, 0, 4),
            };
            AutomationProperties.SetName(digits, string.Join(' ', code.ToCharArray()));
            parts.Add(digits);
            parts.Add(Line(Text.Get("Allow.CodeHint")));
        }
        return Build(Text.Format("Allow.Title", name), parts, Text.Get("Allow.Allow"), Text.Get("Allow.Reject"));
    }

    /// <summary>Accept files: Ask every time. Names are left out when they are hidden.</summary>
    public static FrameworkElement Ask(int count, string device, string what) =>
        Build(count == 1 ? Text.Get("Ask.TitleOne") : Text.Format("Ask.Title", count),
            [Line(Text.Format("Ask.Body", device, what))], Text.Get("Ask.Accept"), Text.Get("Ask.Reject"));

    static TextBlock Line(string text)
    {
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        return t;
    }

    static FrameworkElement Build(string title, IEnumerable<UIElement> body, string ok, string? cancel)
    {
        var panel = new StackPanel();
        var heading = new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.ExtraBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        panel.Children.Add(heading);
        foreach (var b in body) panel.Children.Add(b);

        var acts = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
        var yes = new Button { Content = ok, IsDefault = true, Margin = new Thickness(0, 0, 12, 0) };
        yes.SetResourceReference(FrameworkElement.StyleProperty, "Fill");
        yes.Click += (_, _) => Ui.Close(true);
        acts.Children.Add(yes);
        if (cancel != null)
        {
            var no = new Button { Content = cancel, IsCancel = true };
            no.Click += (_, _) => Ui.Close(false);
            acts.Children.Add(no);
        }
        panel.Children.Add(acts);
        AutomationProperties.SetName(panel, title);
        return panel;
    }
}
