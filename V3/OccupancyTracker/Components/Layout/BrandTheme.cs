using MudBlazor;

namespace OccupancyTracker.Components.Layout;

public static class BrandTheme
{
    public static MudTheme Instance { get; } = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#011e47",
            Secondary = "#0d5bb5",
            Info = "#007c9c",
            Success = "#147a35",
            Warning = "#ffd026",
            WarningContrastText = "#011e47",
            Error = "#c91414"
        },
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = new[] { "Segoe UI", "Helvetica Neue", "Arial", "sans-serif" }
            }
        }
    };
}
