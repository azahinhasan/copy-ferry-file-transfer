using CopyFerry.App.Themes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CopyFerry.App.Controls;

/// <summary>
/// The line icons from docs/redesign/icons/ui (24 x 24, stroke 1.9, round caps), drawn in the current text colour.
/// </summary>
public sealed class Icon : Control
{
    static readonly Dictionary<string, Geometry> Paths = new Dictionary<string, string>
    {
        ["send"] = "M22 2 11 13M22 2l-7 20-4-9-9-4z",
        ["clip"] = "M9 4h6v3H9zM9 5H6v16h12V5h-3",
        ["history"] = "M12 7v5l3 2M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18",
        ["phone"] = "M7 2h10v20H7zM11 18h2",
        ["pc"] = "M3 4h18v12H3zM8 20h8M12 16v4",
        ["settings"] = "M4 7h9M17 7h3M4 17h3M11 17h9M15 5v4M9 15v4",
        ["plus"] = "M12 5v14M5 12h14",
        ["photo"] = "M3 4h18v16H3zM3 17l5-5 4 4 3-3 6 6M15 8h1",
        ["video"] = "M3 6h13v12H3zM16 10l5-3v10l-5-3",
        ["doc"] = "M6 2h8l5 5v15H6zM14 2v5h5M9 13h6M9 17h6",
        ["audio"] = "M9 18V5l11-2v13M9 18a3 3 0 1 1-3-3 3 3 0 0 1 3 3M20 16a3 3 0 1 1-3-3 3 3 0 0 1 3 3",
        ["folder"] = "M3 6h6l2 3h10v11H3z",
        ["link"] = "M10 14a4 4 0 0 0 6 0l3-3a4 4 0 0 0-6-6l-1 1M14 10a4 4 0 0 0-6 0l-3 3a4 4 0 0 0 6 6l1-1",
        ["check"] = "M5 12l5 5 9-10",
        ["home"] = "M4 11l8-7 8 7v9H4z",
        ["more"] = "M12 5v.01M12 12v.01M12 19v.01",
        ["x"] = "M6 6l12 12M18 6L6 18",
        ["trash"] = "M4 6h16M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7M14 10v7",
        ["pin"] = "M9 3h6l-1 7 4 4H6l4-4zM12 14v7",
        ["eye"] = "M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6",
        ["warn"] = "M12 7v6M12 17v.01M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18",
        ["chevron"] = "M6 9l6 6 6-6",
    }.ToDictionary(p => p.Key, p => Freeze(Geometry.Parse(p.Value)));

    static Geometry Freeze(Geometry g) { g.Freeze(); return g; }

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(Icon), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((Icon)d).Build()));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(Icon), new FrameworkPropertyMetadata(20.0, (d, _) => ((Icon)d).Build()));

    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    readonly Path _path = new()
    {
        StrokeStartLineCap = PenLineCap.Square, StrokeEndLineCap = PenLineCap.Square, StrokeLineJoin = PenLineJoin.Miter,
    };

    public Icon()
    {
        Focusable = false;
        IsTabStop = false;
        _path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = this });
        var canvas = new Canvas { Width = 24, Height = 24, Children = { _path } };
        AddVisualChild(_box = new Viewbox { Child = canvas, Stretch = Stretch.Uniform });
        Build();
    }

    readonly Viewbox _box;

    void Build()
    {
        _path.Data = Paths.GetValueOrDefault(Kind ?? "");
        _path.StrokeThickness = Kind == "more" ? 3 : 1.9;
        _box.Width = _box.Height = Size;
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _box;

    protected override Size MeasureOverride(Size constraint) { _box.Measure(constraint); return new Size(Size, Size); }
    protected override Size ArrangeOverride(Size arrangeBounds) { _box.Arrange(new Rect(arrangeBounds)); return arrangeBounds; }
}

/// <summary>The app mark (docs/redesign/icons/app/svg/mark.svg) in the theme's accent colours.</summary>
public sealed class Mark : ContentControl
{
    public Mark()
    {
        Focusable = false;
        IsTabStop = false;
        Width = Height = 30;
        var canvas = new Canvas { Width = 72, Height = 72 };
        var bg = new Rectangle { Width = 72, Height = 72, RadiusX = ThemeManager.Radius.TopLeft, RadiusY = ThemeManager.Radius.TopLeft };
        bg.SetResourceReference(Shape.FillProperty, "Accent");
        var ship = new Path { Data = Geometry.Parse("M24 10H40L50 20V40H24ZM9 44H63L54 56H18Z") };
        ship.SetResourceReference(Shape.FillProperty, "OnAccent");
        var wave = new Path
        {
            Data = Geometry.Parse("M16 62Q21 58 26 62Q31 66 36 62Q41 58 46 62Q51 66 56 62"),
            StrokeThickness = 3.5, StrokeStartLineCap = PenLineCap.Square, StrokeEndLineCap = PenLineCap.Square,
        };
        wave.SetResourceReference(Shape.StrokeProperty, "OnAccent");
        canvas.Children.Add(bg);
        canvas.Children.Add(ship);
        canvas.Children.Add(wave);
        Content = new Viewbox { Child = canvas };
    }
}
