using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CopyFerry.App.Controls;

/// <summary>
/// One line of large text drawn as vector shapes (FormattedText.BuildGeometry), so it stays smooth after moving:
/// a moved TextBlock comes back with ClearType colour fringes (REDESIGN section 3). The line is as tall as the
/// font size, like a TextBlock with LineHeight = FontSize. Not read by screen readers: the parent names it.
/// </summary>
public sealed class VectorText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(VectorText), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Drawn straight after Text in DotBrush, e.g. the accent full stop.</summary>
    public static readonly DependencyProperty DotProperty = DependencyProperty.Register(
        nameof(Dot), typeof(string), typeof(VectorText), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty DotBrushProperty = DependencyProperty.Register(
        nameof(DotBrush), typeof(Brush), typeof(VectorText), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(typeof(VectorText),
        new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(VectorText),
        new FrameworkPropertyMetadata(SystemFonts.MessageFontSize, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(typeof(VectorText),
        new FrameworkPropertyMetadata(FontWeights.Normal, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(VectorText),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string Dot { get => (string)GetValue(DotProperty); set => SetValue(DotProperty, value); }
    public Brush? DotBrush { get => (Brush?)GetValue(DotBrushProperty); set => SetValue(DotBrushProperty, value); }
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => (FontWeight)GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    Geometry _text = Geometry.Empty, _dot = Geometry.Empty;

    protected override Size MeasureOverride(Size available)
    {
        var text = Format(Text);
        var dot = Format(Dot);
        _text = text.BuildGeometry(new Point(0, 0));
        _dot = dot.BuildGeometry(new Point(text.WidthIncludingTrailingWhitespace, 0));
        return new Size(text.WidthIncludingTrailingWhitespace + dot.WidthIncludingTrailingWhitespace, FontSize);
    }

    FormattedText Format(string s) => new(s, CultureInfo.CurrentUICulture, FlowDirection,
        new Typeface(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal), FontSize, Brushes.Black,
        VisualTreeHelper.GetDpi(this).PixelsPerDip) { LineHeight = FontSize };

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawGeometry(Foreground, null, _text);
        dc.DrawGeometry(DotBrush ?? Foreground, null, _dot);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) => InvalidateMeasure();
}
