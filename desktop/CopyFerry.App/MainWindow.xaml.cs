using CopyFerry.App.Controls;
using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.App.Themes;
using CopyFerry.App.ViewModels;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CopyFerry.App;

public partial class MainWindow : Window, IUiHost
{
    const double RailBelow = 700;
    readonly Queue<(FrameworkElement Content, TaskCompletionSource<bool> Done)> _waiting = new();
    (FrameworkElement Content, TaskCompletionSource<bool> Done, IInputElement? Focus)? _dialog;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.SelectedPage))
                Dispatcher.BeginInvoke(() => Motion.Rise(Page), DispatcherPriority.Loaded);
        };
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
        PreviewKeyDown += OnKey;
        DragEnter += OnDrag;
        DragOver += OnDrag;
        DragLeave += (_, e) =>
        {
            var p = e.GetPosition(this);
            if (p.X <= 0 || p.Y <= 0 || p.X >= ActualWidth || p.Y >= ActualHeight) ShowDrop(false);
        };
        Drop += OnDrop;
        Ui.Host = this;
    }

    MainViewModel Vm => (MainViewModel)DataContext;

    /// <summary>Set by the tray's Quit: closing then really exits.</summary>
    public bool Quitting { get; set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Keep in tray: closing hides the window; transfers and clipboard sync keep running.
        if (!Quitting && Prefs.KeepInTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    /// <summary>Below 700 wide the sidebar becomes a 64 rail of icons.</summary>
    void Fit(double width)
    {
        var rail = width < RailBelow;
        Side.Width = rail ? 64 : 218;
        Side.Padding = rail ? new Thickness(9, 18, 9, 18) : new Thickness(14, 22, 14, 22);
        Resources["NavLabelVis"] = rail ? Visibility.Collapsed : Visibility.Visible;
        Resources["PagePadding"] = rail ? new Thickness(18, 24, 18, 24) : new Thickness(32, 28, 32, 28);
        Nav.HorizontalContentAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        foreach (var item in Nav.Items)
            if (Nav.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem li) li.Padding = new Thickness(rail ? 0 : 13, 0, rail ? 0 : 13, 0);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Fit(ActualWidth);
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _dialog != null)
        {
            CloseDialog(null, false);
            e.Handled = true;
        }
    }

    // ---- Device chip: with 2 or more paired devices, pick the one sends go to ----

    void OpenChip(object sender, RoutedEventArgs e)
    {
        var list = Vm.DeviceChoices();
        if (list.Count <= 1) { Vm.SelectedPage = Vm.Devices; return; }
        // Sends and lists follow the active device, so it stays put while files move.
        if (Vm.IsBusy) { Ui.Toast(Text.Get("Chip.Busy")); return; }
        // As wide as the chip (170 at least, for the narrow rail), and it slides up as it opens.
        var menu = new ContextMenu { PlacementTarget = Chip, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, Width = Math.Max(Chip.ActualWidth, 170) };
        menu.Opened += (_, _) => Motion.Rise(menu, 10, 220);
        foreach (var d in list)
        {
            var state = Text.Get(d.Connected ? "Status.Connected" : "Status.Offline");
            // Name over status, like the chip, so long names fit the chip's width.
            var row = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
            var name = new TextBlock { Text = d.Name, TextTrimming = TextTrimming.CharacterEllipsis };
            row.Children.Add(name);
            var muted = new TextBlock { Text = state, FontSize = 12, FontWeight = FontWeights.Normal };
            muted.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            row.Children.Add(muted);
            var item = new MenuItem { Header = row };
            // The active device is highlighted: tinted row, name in the accent colour.
            if (d.Active) { item.SetResourceReference(BackgroundProperty, "Tint"); name.SetResourceReference(TextBlock.ForegroundProperty, "Accent"); }
            AutomationProperties.SetName(item, d.Active ? Text.Format("Chip.Active", d.Name) + ", " + state : d.Name + ", " + state);
            var id = d.Id;
            item.Click += (_, _) => Vm.MakeActive(id);
            menu.Items.Add(item);
        }
        var manage = new MenuItem { Header = Text.Get("Chip.Manage") };
        manage.Click += (_, _) => Vm.SelectedPage = Vm.Devices;
        menu.Items.Add(manage);
        menu.IsOpen = true;
    }

    // ---- Drop anywhere ----

    void OnDrag(object sender, DragEventArgs e)
    {
        var ok = _dialog == null && e.Data.GetDataPresent(DataFormats.FileDrop) && Vm.Send.CanSend;
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        if (ok) DropText.SetResourceReference(TextBlock.TextProperty, Prefs.ReviewFirst ? "Send.ReleaseAdd" : "Send.Release");
        ShowDrop(ok);
        e.Handled = true;
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        ShowDrop(false);
        if (_dialog != null || e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
        Vm.SelectedPage = Vm.Send;
        Vm.Send.Send(paths);
    }

    void ShowDrop(bool show)
    {
        if ((DropLayer.Visibility == Visibility.Visible) == show) return;
        DropLayer.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) Motion.To(DropLayer, OpacityProperty, 1, 150, from: 0);
    }

    // ---- Dialogs: one at a time, the rest wait their turn ----

    public FrameworkElement? Dialog => _dialog?.Content;

    public Task<bool> ShowDialog(FrameworkElement content)
    {
        var done = new TaskCompletionSource<bool>();
        _waiting.Enqueue((content, done));
        if (_dialog == null) Next();
        return done.Task;
    }

    void Next()
    {
        if (!_waiting.TryDequeue(out var d)) return;
        _dialog = (d.Content, d.Done, Keyboard.FocusedElement);
        DialogHost.Content = d.Content;
        DialogLayer.Visibility = Visibility.Visible;
        AutomationProperties.SetName(DialogCard, AutomationProperties.GetName(d.Content));
        Motion.To(DialogLayer, OpacityProperty, 1, 200, from: 0);
        Motion.Rise(DialogCard, from: 30, ms: 300);
        Dispatcher.BeginInvoke(() => Motion.FocusFirst(DialogCard), DispatcherPriority.Input);
    }

    public void CloseDialog(FrameworkElement? content, bool result)
    {
        if (_dialog is { } open && (content == null || content == open.Content))
        {
            _dialog = null;
            DialogHost.Content = null;
            DialogLayer.Visibility = Visibility.Collapsed;
            open.Focus?.Focus();
            open.Done.TrySetResult(result);
            Next();
            return;
        }
        if (content == null) return;
        // Still waiting: drop it from the queue.
        var keep = _waiting.Where(w => w.Content != content).ToList();
        foreach (var w in _waiting.Where(w => w.Content == content)) w.Done.TrySetResult(result);
        _waiting.Clear();
        foreach (var w in keep) _waiting.Enqueue(w);
    }

    // ---- Messages ----

    public void Toast(string text, string? action, Action? onAction, Action? onExpired)
    {
        // At most two: the oldest leaves at once (and counts as expired).
        while (Toasts.Children.Count >= 2) ((Action)((FrameworkElement)Toasts.Children[0]).Tag).Invoke();

        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 7, 10, 7), VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Bg");
        AutomationProperties.SetLiveSetting(label, AutomationLiveSetting.Polite);
        var row = new DockPanel();
        var box = new Border { CornerRadius = ThemeManager.Radius, Padding = new Thickness(16, 4, 6, 4), MinHeight = 44, Margin = new Thickness(0, 8, 0, 0), Child = row, HorizontalAlignment = HorizontalAlignment.Center };
        box.SetResourceReference(Border.BackgroundProperty, "Text");

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
        var closed = false;
        void Close(bool expired)
        {
            if (closed) return;
            closed = true;
            timer.Stop();
            Toasts.Children.Remove(box);
            if (expired) onExpired?.Invoke();
        }
        box.Tag = (Action)(() => Close(true));
        timer.Tick += (_, _) => Close(true);

        if (action != null)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = action, TextDecorations = TextDecorations.Underline, FontWeight = FontWeights.ExtraBold },
                MinHeight = 38, MinWidth = 44, Padding = new Thickness(10, 0, 10, 0), BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            };
            button.SetResourceReference(ForegroundProperty, "Bg");
            button.Click += (_, _) => { Close(false); onAction?.Invoke(); };
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
        }
        row.Children.Add(label);
        Toasts.Children.Add(box);
        Motion.Rise(box, from: 26, ms: 300);
        timer.Start();
        if (UIElementAutomationPeer.CreatePeerForElement(label) is { } peer) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    // ---- Fly: a file leaves for the phone, or arrives from it ----

    /// <summary>An accent square flies from the page to the device chip (750 ms).</summary>
    public void FlyOut(string kind)
    {
        if (!Motion.Enabled || !IsVisible || FlyLayer.ActualWidth == 0) return;
        var from = Page.TranslatePoint(new Point(Page.ActualWidth / 2, Page.ActualHeight * 0.35), FlyLayer);
        var to = Chip.TranslatePoint(new Point(28, Chip.ActualHeight / 2), FlyLayer);
        Fly(kind, from, to, 750, endScale: 0.35);
    }

    /// <summary>Something arrives: the square drops in from the top (450 ms).</summary>
    public void FlyIn(string kind)
    {
        if (!Motion.Enabled || !IsVisible || FlyLayer.ActualWidth == 0) return;
        var x = Page.TranslatePoint(new Point(Page.ActualWidth / 2, 0), FlyLayer).X;
        Fly(kind, new Point(x, -40), new Point(x, FlyLayer.ActualHeight * 0.3), 450, endScale: 0.8);
    }

    void Fly(string kind, Point from, Point to, double ms, double endScale)
    {
        var icon = new Icon { Kind = kind, Size = 24 };
        icon.SetResourceReference(ForegroundProperty, "OnAccent");
        var square = new Border { Width = 52, Height = 52, CornerRadius = ThemeManager.Radius, Child = icon, RenderTransformOrigin = new Point(0.5, 0.5) };
        square.SetResourceReference(Border.BackgroundProperty, "Accent");
        var scale = new ScaleTransform();
        var move = new TranslateTransform(from.X - 26, from.Y - 26);
        square.RenderTransform = new TransformGroup { Children = { scale, move } };
        FlyLayer.Children.Add(square);

        var d = TimeSpan.FromMilliseconds(ms);
        var x = new DoubleAnimation(to.X - 26, d) { EasingFunction = Motion.Out };
        var y = new DoubleAnimation(to.Y - 26, d) { EasingFunction = new BezierEase { X1 = 0.5, Y1 = 0, X2 = 0.2, Y2 = 1 } }; // a slight arc
        var s = new DoubleAnimation(1, endScale, d) { EasingFunction = Motion.Out };
        var fade = new DoubleAnimationUsingKeyFrames { Duration = d };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.7)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        fade.Completed += (_, _) => FlyLayer.Children.Remove(square);
        move.BeginAnimation(TranslateTransform.XProperty, x);
        move.BeginAnimation(TranslateTransform.YProperty, y);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, s);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, s);
        square.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Back from the tray, the taskbar or behind other windows.</summary>
    public void Reveal()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
}
