using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace CopyFerry.App.Themes;

/// <summary>cubic-bezier(x1, y1, x2, y2), the CSS timing curve. REDESIGN section 7 calls (0.2, 0.8, 0.2, 1) "out".</summary>
public sealed class BezierEase : EasingFunctionBase
{
    public double X1 { get; init; } = 0.2;
    public double Y1 { get; init; } = 0.8;
    public double X2 { get; init; } = 0.2;
    public double Y2 { get; init; } = 1;

    public BezierEase() => EasingMode = EasingMode.EaseIn; // EaseIn = use EaseInCore as written

    protected override double EaseInCore(double x)
    {
        // Solve bx(t) = x by Newton steps, then return by(t).
        var t = x;
        for (var i = 0; i < 8; i++)
        {
            var err = Bez(t, X1, X2) - x;
            var d = 3 * (1 - t) * (1 - t) * X1 + 6 * (1 - t) * t * (X2 - X1) + 3 * t * t * (1 - X2);
            if (Math.Abs(err) < 1e-5 || d == 0) break;
            t = Math.Clamp(t - err / d, 0, 1);
        }
        return Bez(t, Y1, Y2);
    }

    static double Bez(double t, double p1, double p2) => 3 * (1 - t) * (1 - t) * t * p1 + 3 * (1 - t) * t * t * p2 + t * t * t;

    protected override Freezable CreateInstanceCore() => new BezierEase();
}

/// <summary>
/// Every animation in the app (REDESIGN section 7), as attached behaviours. Only opacity and transforms move.
/// With Windows animations turned off (reduced motion) all of them jump straight to the end state.
/// </summary>
public static class Motion
{
    public static bool Enabled => SystemParameters.ClientAreaAnimation;
    public static readonly IEasingFunction Out = Freeze(new BezierEase());

    static IEasingFunction Freeze(BezierEase e) { e.Freeze(); return e; }

    public static Duration Ms(double ms) => new(TimeSpan.FromMilliseconds(Enabled ? ms : 0));

    /// <summary>Animates, or sets at once with reduced motion.</summary>
    public static void To(IAnimatable target, DependencyProperty p, double to, double ms, IEasingFunction? ease = null, double? from = null)
    {
        if (!Enabled) { target.BeginAnimation(p, null); ((DependencyObject)target).SetValue(p, to); return; }
        var a = new DoubleAnimation(to, Ms(ms)) { EasingFunction = ease ?? Out };
        if (from is { } f) a.From = f;
        target.BeginAnimation(p, a);
    }

    // ---- Buttons: hover up 2 px, press to 97% (150 ms) ----

    public static readonly DependencyProperty LiftProperty = DependencyProperty.RegisterAttached(
        "Lift", typeof(bool), typeof(Motion), new PropertyMetadata(false, (d, e) =>
        {
            if (d is not ButtonBase b || e.NewValue is not true) return;
            var scale = new ScaleTransform();
            var move = new TranslateTransform();
            b.RenderTransformOrigin = new Point(0.5, 0.5);
            b.RenderTransform = new TransformGroup { Children = { scale, move } };
            b.MouseEnter += (_, _) => { if (b.IsEnabled) To(move, TranslateTransform.YProperty, -2, 150); };
            b.MouseLeave += (_, _) => { To(move, TranslateTransform.YProperty, 0, 150); Press(scale, 1); };
            b.PreviewMouseLeftButtonDown += (_, _) => Press(scale, 0.97);
            b.PreviewMouseLeftButtonUp += (_, _) => Press(scale, 1);
        }));

    static void Press(ScaleTransform s, double to)
    {
        To(s, ScaleTransform.ScaleXProperty, to, 150);
        To(s, ScaleTransform.ScaleYProperty, to, 150);
    }

    public static void SetLift(DependencyObject d, bool v) => d.SetValue(LiftProperty, v);
    public static bool GetLift(DependencyObject d) => (bool)d.GetValue(LiftProperty);

    // ---- Switch knob: slides to X (220 ms) ----

    public static readonly DependencyProperty SlideXProperty = DependencyProperty.RegisterAttached(
        "SlideX", typeof(double), typeof(Motion), new PropertyMetadata(0.0, (d, e) =>
        {
            if (d is not UIElement el) return;
            if (el.RenderTransform is not TranslateTransform t) el.RenderTransform = t = new TranslateTransform();
            To(t, TranslateTransform.XProperty, (double)e.NewValue, el.IsLoaded() ? 220 : 0);
        }));

    public static void SetSlideX(DependencyObject d, double v) => d.SetValue(SlideXProperty, v);
    public static double GetSlideX(DependencyObject d) => (double)d.GetValue(SlideXProperty);

    static bool IsLoaded(this UIElement e) => e is FrameworkElement f && f.IsLoaded;

    // ---- Progress bar: scale between real updates, linear, never ahead of the bytes ----

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.RegisterAttached(
        "Progress", typeof(double), typeof(Motion), new PropertyMetadata(0.0, (d, e) =>
        {
            if (d is not FrameworkElement el) return;
            if (el.RenderTransform is not ScaleTransform s)
            {
                el.RenderTransformOrigin = new Point(0, 0.5);
                el.RenderTransform = s = new ScaleTransform(0, 1);
            }
            var to = Math.Clamp((double)e.NewValue, 0, 1);
            if (!Enabled || !el.IsLoaded) { s.BeginAnimation(ScaleTransform.ScaleXProperty, null); s.ScaleX = to; return; }
            s.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(200)));
        }));

    public static void SetProgress(DependencyObject d, double v) => d.SetValue(ProgressProperty, v);
    public static double GetProgress(DependencyObject d) => (double)d.GetValue(ProgressProperty);

    // ---- New row: moves down 14 px and fades in while the rows below slide to make space (450 ms) ----

    public static readonly DependencyProperty EnterProperty = DependencyProperty.RegisterAttached(
        "Enter", typeof(bool), typeof(Motion), new PropertyMetadata(false, (d, e) =>
        {
            if (d is FrameworkElement el && e.NewValue is true && Enabled) el.Loaded += PlayEnter;
        }));

    static void PlayEnter(object sender, RoutedEventArgs e)
    {
        var el = (FrameworkElement)sender;
        el.Loaded -= PlayEnter;
        var move = new TranslateTransform(0, -14);
        el.RenderTransform = move;
        el.Opacity = 0;
        el.ClipToBounds = true;
        // Growing MaxHeight pushes the rows below down smoothly instead of jumping.
        el.BeginAnimation(FrameworkElement.MaxHeightProperty, new DoubleAnimation(0, 120, TimeSpan.FromMilliseconds(450)) { EasingFunction = Out, FillBehavior = FillBehavior.Stop });
        To(move, TranslateTransform.YProperty, 0, 450);
        To(el, UIElement.OpacityProperty, 1, 450);
    }

    public static void SetEnter(DependencyObject d, bool v) => d.SetValue(EnterProperty, v);
    public static bool GetEnter(DependencyObject d) => (bool)d.GetValue(EnterProperty);

    /// <summary>Screen change: content rises slightly and fades in (350 ms).</summary>
    public static void Rise(FrameworkElement el, double from = 22, double ms = 350)
    {
        if (!Enabled) { el.Opacity = 1; el.RenderTransform = Transform.Identity; return; }
        var move = new TranslateTransform(0, from);
        el.RenderTransform = move;
        To(move, TranslateTransform.YProperty, 0, ms);
        To(el, UIElement.OpacityProperty, 1, ms, from: 0);
    }

    // ---- Connected dot: soft ring pulse, 2.2 s loop, only while visible in a shown window ----

    public static readonly DependencyProperty PulseProperty = DependencyProperty.RegisterAttached(
        "Pulse", typeof(bool), typeof(Motion), new PropertyMetadata(false, (d, e) =>
        {
            if (d is not FrameworkElement el) return;
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            if (el.RenderTransform is not ScaleTransform) el.RenderTransform = new ScaleTransform(1, 1);
            if (el.Tag is not "pulse-wired")
            {
                el.Tag = "pulse-wired";
                el.IsVisibleChanged += (_, _) => UpdatePulse(el);
                el.Loaded += (_, _) =>
                {
                    if (Window.GetWindow(el) is { } w) w.StateChanged += (_, _) => UpdatePulse(el);
                    UpdatePulse(el);
                };
            }
            UpdatePulse(el);
        }));

    static void UpdatePulse(FrameworkElement el)
    {
        var run = GetPulse(el) && Enabled && el.IsVisible && Window.GetWindow(el) is { WindowState: not WindowState.Minimized };
        var s = (ScaleTransform)el.RenderTransform;
        if (!run)
        {
            s.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            s.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.Opacity = 0;
            return;
        }
        var grow = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(2.2), RepeatBehavior = RepeatBehavior.Forever };
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0)));
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(3, KeyTime.FromPercent(0.7), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        grow.KeyFrames.Add(new DiscreteDoubleKeyFrame(3, KeyTime.FromPercent(1)));
        var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(2.2), RepeatBehavior = RepeatBehavior.Forever };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.6, KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.7)));
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        s.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        el.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    public static void SetPulse(DependencyObject d, bool v) => d.SetValue(PulseProperty, v);
    public static bool GetPulse(DependencyObject d) => (bool)d.GetValue(PulseProperty);

    // ---- Done: the tick draws itself with a small pop (450 ms) ----

    public static readonly DependencyProperty DrawProperty = DependencyProperty.RegisterAttached(
        "Draw", typeof(bool), typeof(Motion), new PropertyMetadata(false, (d, e) =>
        {
            if (d is FrameworkElement el && e.NewValue is true && Enabled) el.Loaded += PlayDraw;
        }));

    static void PlayDraw(object sender, RoutedEventArgs e)
    {
        var el = (FrameworkElement)sender;
        el.Loaded -= PlayDraw;
        var pop = new ScaleTransform();
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = pop;
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(400) };
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0.6, KeyTime.FromPercent(0)));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromPercent(0.6), Out));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), Out));
        pop.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        pop.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        foreach (var p in Descendants<Path>(el))
        {
            p.StrokeDashArray = [24 / p.StrokeThickness];
            p.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(24 / p.StrokeThickness, 0, TimeSpan.FromMilliseconds(450)) { EasingFunction = Out });
        }
    }

    public static void SetDraw(DependencyObject d, bool v) => d.SetValue(DrawProperty, v);
    public static bool GetDraw(DependencyObject d) => (bool)d.GetValue(DrawProperty);

    // ---- Failed: the bar stops and turns muted (200 ms), no shaking. Done by a fade in the row template. ----

    public static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var x in Descendants<T>(c)) yield return x;
        }
    }

    /// <summary>Keyboard focus inside something that just appeared.</summary>
    public static void FocusFirst(DependencyObject root) =>
        (Descendants<Control>(root).FirstOrDefault(c => c.Focusable && c.IsEnabled && c.IsVisible) as IInputElement)?.Focus();
}
