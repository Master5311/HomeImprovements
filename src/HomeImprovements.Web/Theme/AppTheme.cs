using MudBlazor;

namespace HomeImprovements.Web.Theme;

/// <summary>The blue MudBlazor theme (light and dark palettes).</summary>
public static class AppTheme
{
    public const string PrimaryHex = "#1565C0";

    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = PrimaryHex,                 // Blue 800
            PrimaryContrastText = "#FFFFFF",
            Secondary = "#42A5F5",                // Blue 400
            SecondaryContrastText = "#0B1622",    // dark text: white on this light blue is too faint
            Tertiary = "#0D47A1",                 // Blue 900
            TertiaryContrastText = "#FFFFFF",
            Info = "#0277BD",                     // Light Blue 800 (the lighter 700 has too little contrast with white)
            Success = "#2E7D32",                  // limit reached
            Warning = "#F9A825",                  // close to the limit
            WarningContrastText = "#1B1B1B",
            Background = "#F5F8FC",
            Surface = "#FFFFFF",
            AppbarBackground = PrimaryHex,
            AppbarText = "#FFFFFF",
            DrawerBackground = "#FFFFFF",
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#90CAF9",
            PrimaryContrastText = "#0B1622",
            Secondary = "#64B5F6",
            SecondaryContrastText = "#0B1622",
            Tertiary = "#1E88E5",
            TertiaryContrastText = "#0B1622",
            Info = "#4FC3F7",
            InfoContrastText = "#0B1622",
            Success = "#66BB6A",
            SuccessContrastText = "#0B1622",
            Warning = "#FFD54F",
            WarningContrastText = "#1B1B1B",
            Background = "#0B1622",
            Surface = "#132235",
            AppbarBackground = "#0D2A4D",
            AppbarText = "#FFFFFF",
            DrawerBackground = "#132235",
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "8px",
            DrawerWidthLeft = "260px",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["Roboto", "Helvetica", "Arial", "sans-serif"],
            },
        },
    };
}
