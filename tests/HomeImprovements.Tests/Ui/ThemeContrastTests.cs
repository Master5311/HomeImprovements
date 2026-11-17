using HomeImprovements.Web.Theme;
using MudBlazor.Utilities;

namespace HomeImprovements.Tests.Ui;

/// <summary>Text on every coloured surface must reach WCAG AA (4.5:1) in both palettes.</summary>
public class ThemeContrastTests
{
    private const double MinimumContrast = 4.5;

    [Fact]
    public void LightPalette_TextIsReadable()
    {
        var p = AppTheme.Theme.PaletteLight;

        AssertReadable("light",
            ("Primary", p.Primary, p.PrimaryContrastText),
            ("Secondary", p.Secondary, p.SecondaryContrastText),
            ("Tertiary", p.Tertiary, p.TertiaryContrastText),
            ("Info", p.Info, p.InfoContrastText),
            ("Success", p.Success, p.SuccessContrastText),
            ("Warning", p.Warning, p.WarningContrastText),
            ("Appbar", p.AppbarBackground, p.AppbarText),
            ("Text on background", p.Background, p.TextPrimary),
            ("Text on surface", p.Surface, p.TextPrimary));
    }

    [Fact]
    public void DarkPalette_TextIsReadable()
    {
        var p = AppTheme.Theme.PaletteDark;

        AssertReadable("dark",
            ("Primary", p.Primary, p.PrimaryContrastText),
            ("Secondary", p.Secondary, p.SecondaryContrastText),
            ("Tertiary", p.Tertiary, p.TertiaryContrastText),
            ("Info", p.Info, p.InfoContrastText),
            ("Success", p.Success, p.SuccessContrastText),
            ("Warning", p.Warning, p.WarningContrastText),
            ("Appbar", p.AppbarBackground, p.AppbarText),
            ("Text on background", p.Background, p.TextPrimary),
            ("Text on surface", p.Surface, p.TextPrimary));
    }

    [Fact]
    public void PrimaryIsBlue_InBothPalettes()
    {
        // Blue: the blue channel dominates.
        foreach (var color in new[] { AppTheme.Theme.PaletteLight.Primary, AppTheme.Theme.PaletteDark.Primary })
        {
            Assert.True(color.B > color.R && color.B > color.G, $"{color} is not blue");
        }
    }

    private static void AssertReadable(string palette, params (string Name, MudColor Background, MudColor Text)[] pairs)
    {
        var failures = pairs
            .Select(p => (p.Name, Ratio: Contrast(p.Background, p.Text)))
            .Where(p => p.Ratio < MinimumContrast)
            .Select(p => $"{palette}/{p.Name}: {p.Ratio:0.00}:1")
            .ToList();

        Assert.True(failures.Count == 0, "Contrast below 4.5:1 for " + string.Join(", ", failures));
    }

    private static double Contrast(MudColor a, MudColor b)
    {
        var (lighter, darker) = Luminance(a) >= Luminance(b) ? (Luminance(a), Luminance(b)) : (Luminance(b), Luminance(a));
        return (lighter + 0.05) / (darker + 0.05);
    }

    // WCAG relative luminance.
    private static double Luminance(MudColor c)
    {
        static double Channel(byte value)
        {
            var s = value / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
