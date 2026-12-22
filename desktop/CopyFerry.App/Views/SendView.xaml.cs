using CopyFerry.App.Strings;
using CopyFerry.App.Themes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CopyFerry.App.Views;

public partial class SendView : UserControl
{
    readonly string[] _words = Text.Get("Send.Words").Split('|');
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2.6) };
    Window? _window;
    int _index;

    public SendView()
    {
        InitializeComponent();
        Word.Text = _words[0];
        _timer.Tick += (_, _) => Next();
        // The loop runs only while the page shows in a visible window (REDESIGN section 7).
        IsVisibleChanged += (_, _) => UpdateLoop();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window != null) _window.StateChanged += OnWindowState;
            UpdateLoop();
        };
        Unloaded += (_, _) =>
        {
            if (_window != null) _window.StateChanged -= OnWindowState;
            _timer.Stop();
        };
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    void OnWindowState(object? sender, EventArgs e) => UpdateLoop();

    void UpdateLoop()
    {
        var run = Motion.Enabled && IsVisible && _window is { WindowState: not WindowState.Minimized, IsVisible: true };
        if (run) _timer.Start(); else _timer.Stop();
    }

    /// <summary>84 px, smaller in a narrow window (the prototype's clamp(50px, 9.5cqi, 88px)).</summary>
    void Fit(double width)
    {
        var size = Math.Clamp(width * 0.095, 50, 84);
        First.FontSize = size;
        Word.FontSize = size;
    }

    /// <summary>The old word leaves upward (250 ms), the new one rises in (450 ms).</summary>
    void Next()
    {
        var h = Math.Max(Line.ActualHeight, 1);
        var leave = new DoubleAnimation(0, -0.7 * h, TimeSpan.FromMilliseconds(250)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(250));
        leave.Completed += (_, _) =>
        {
            _index = (_index + 1) % _words.Length;
            Word.Text = _words[_index];
            var rise = new DoubleAnimation(0.6 * h, 0, TimeSpan.FromMilliseconds(450)) { EasingFunction = Motion.Out };
            rise.Completed += (_, _) => Rest();
            WordMove.BeginAnimation(TranslateTransform.YProperty, rise);
            Word.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = Motion.Out });
        };
        WordMove.BeginAnimation(TranslateTransform.YProperty, leave);
        Word.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Drops the held animations and pins the word at exactly Y = 0 and Opacity = 1.</summary>
    void Rest()
    {
        WordMove.BeginAnimation(TranslateTransform.YProperty, null);
        Word.BeginAnimation(OpacityProperty, null);
        WordMove.Y = 0;
        Word.Opacity = 1;
    }

    void OpenChoices(object sender, RoutedEventArgs e)
    {
        More.ContextMenu.PlacementTarget = More;
        More.ContextMenu.Placement = PlacementMode.Bottom;
        More.ContextMenu.IsOpen = true;
    }
}

/// <summary>The headline, read once as "Send anything" instead of the changing word (REDESIGN section 9).</summary>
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
