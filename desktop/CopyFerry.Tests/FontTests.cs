using System.Windows;
using System.Windows.Media;

namespace CopyFerry.Tests;

/// <summary>REDESIGN section 3: every Inter weight the app uses is a real face, never a fallback font or fake bold.</summary>
public class FontTests
{
    [Theory]
    [InlineData(400, "Inter_400Regular.ttf")]
    [InlineData(500, "Inter_500Medium.ttf")]
    [InlineData(600, "Inter_600SemiBold.ttf")]
    [InlineData(700, "Inter_700Bold.ttf")]
    [InlineData(800, "Inter_800ExtraBold.ttf")]
    public void Inter_loads_its_own_face_at_each_weight(int weight, string file)
    {
        // Same family name the app uses: "./Fonts/#Inter" (ThemeManager).
        var dir = new Uri(Path.Combine(AppContext.BaseDirectory, "fonts") + Path.DirectorySeparatorChar);
        var face = new Typeface(new FontFamily(dir, "./#Inter"), FontStyles.Normal, FontWeight.FromOpenTypeWeight(weight), FontStretches.Normal);

        Assert.True(face.TryGetGlyphTypeface(out var glyphs));
        Assert.Equal(file, Path.GetFileName(glyphs.FontUri.LocalPath), ignoreCase: true); // WPF upper-cases the path
        Assert.Equal(weight, glyphs.Weight.ToOpenTypeWeight());
        Assert.Equal(StyleSimulations.None, glyphs.StyleSimulations);
    }
}
