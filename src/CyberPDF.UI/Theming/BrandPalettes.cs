using CyberPDF.Common.Settings;

namespace CyberPDF.UI.Theming;

/// <summary>
/// Five semantic icon colors decoupled from UI chrome text and button accents,
/// matching the global calibrated table in <c>_Branding/palette.json</c>.
/// </summary>
public readonly record struct BrandPalette(Color Base, Color Mid, Color Bright, Color Tab, Color Line);

/// <summary>
/// Provides calibrated adaptive branding palettes and derived wordmark colors
/// across all three themes and ten accent tints.
/// </summary>
public static class BrandPalettes
{
    private static readonly Dictionary<AppTheme, Dictionary<string, BrandPalette>> Table = new()
    {
        [AppTheme.Default] = new(StringComparer.OrdinalIgnoreCase)
        {
            [AccentTints.Cyan]   = P("#11161f", "#249bb3", "#5fd4e8", "#7bc6d4", "#e6e8ec"),
            [AccentTints.Blue]   = P("#11161f", "#4b83d6", "#7caef5", "#9fc2f5", "#e6e8ec"),
            [AccentTints.Violet] = P("#11161f", "#8c6dc7", "#b89ced", "#cab5f2", "#e6e8ec"),
            [AccentTints.Pink]   = P("#11161f", "#c45b8f", "#e88cb8", "#f0b0ce", "#e6e8ec"),
            [AccentTints.Rose]   = P("#11161f", "#c2526b", "#e88298", "#f0a8b8", "#e6e8ec"),
            [AccentTints.Red]    = P("#11161f", "#c45454", "#eb8383", "#f2a8a8", "#e6e8ec"),
            [AccentTints.Coral]  = P("#11161f", "#c76d50", "#eb977a", "#f2b8a2", "#e6e8ec"),
            [AccentTints.Amber]  = P("#11161f", "#bf8b38", "#e5b865", "#edd093", "#e6e8ec"),
            [AccentTints.Green]  = P("#11161f", "#439c68", "#76cc98", "#9fd9b6", "#e6e8ec"),
            [AccentTints.Silver] = P("#11161f", "#87919e", "#bcc5d1", "#d2d8e0", "#e6e8ec"),
        },
        [AppTheme.Gray] = new(StringComparer.OrdinalIgnoreCase)
        {
            [AccentTints.Cyan]   = P("#1c1c20", "#249bb3", "#5fd4e8", "#7bc6d4", "#e2e2e6"),
            [AccentTints.Blue]   = P("#1c1c20", "#4b83d6", "#7caef5", "#9fc2f5", "#e2e2e6"),
            [AccentTints.Violet] = P("#1c1c20", "#8c6dc7", "#b89ced", "#cab5f2", "#e2e2e6"),
            [AccentTints.Pink]   = P("#1c1c20", "#c45b8f", "#e88cb8", "#f0b0ce", "#e2e2e6"),
            [AccentTints.Rose]   = P("#1c1c20", "#c2526b", "#e88298", "#f0a8b8", "#e2e2e6"),
            [AccentTints.Red]    = P("#1c1c20", "#c45454", "#eb8383", "#f2a8a8", "#e2e2e6"),
            [AccentTints.Coral]  = P("#1c1c20", "#c76d50", "#eb977a", "#f2b8a2", "#e2e2e6"),
            [AccentTints.Amber]  = P("#1c1c20", "#bf8b38", "#e5b865", "#edd093", "#e2e2e6"),
            [AccentTints.Green]  = P("#1c1c20", "#439c68", "#76cc98", "#9fd9b6", "#e2e2e6"),
            [AccentTints.Silver] = P("#1c1c1c", "#8e8e8e", "#c2c2c2", "#d6d6d6", "#e2e2e2"),
        },
        [AppTheme.Light] = new(StringComparer.OrdinalIgnoreCase)
        {
            [AccentTints.Cyan]   = P("#1a2430", "#1f8499", "#1993ad", "#5cb3c4", "#f0f3f7"),
            [AccentTints.Blue]   = P("#19202e", "#3b6fc2", "#3f78d1", "#7fa6e0", "#f0f4fa"),
            [AccentTints.Violet] = P("#1e1a2b", "#7658b5", "#7e5ec2", "#a892d6", "#f4f1fa"),
            [AccentTints.Pink]   = P("#241821", "#b0487c", "#bd4d85", "#d689b0", "#f8f0f5"),
            [AccentTints.Rose]   = P("#24181e", "#b0405a", "#bd4560", "#d68396", "#f8f0f3"),
            [AccentTints.Red]    = P("#241818", "#b04545", "#bd4a4a", "#d68989", "#f8f1f1"),
            [AccentTints.Coral]  = P("#211c1e", "#b55b3e", "#c46243", "#d99882", "#f5f2f0"),
            [AccentTints.Amber]  = P("#241e16", "#a67326", "#b87e28", "#cfa96b", "#f8f5ee"),
            [AccentTints.Green]  = P("#18241e", "#338556", "#37945e", "#76b891", "#f0f7f2"),
            [AccentTints.Silver] = P("#1f242c", "#7a8391", "#626c7a", "#a5adb8", "#f1f3f6"),
        },
    };

    /// <summary>
    /// Resolves the calibrated icon palette for the requested theme and tint id.
    /// Unknown themes or tint ids fall back to Default/Cyan.
    /// </summary>
    public static BrandPalette Resolve(AppTheme theme, string? tintId)
    {
        var themeTable = Table.TryGetValue(theme, out var found) ? found : Table[AppTheme.Default];
        var normalized = AccentTints.Normalize(tintId);
        return themeTable.TryGetValue(normalized, out var palette) ? palette : themeTable[AccentTints.Cyan];
    }

    /// <summary>
    /// Computes the suite-standard wordmark suffix color: 55% <paramref name="bright"/>
    /// blended with 45% <paramref name="text"/> in sRGB.
    /// </summary>
    public static Color MixWordmarkSuffix(Color bright, Color text) => Color.FromArgb(
        255,
        (int)Math.Round(bright.R * 0.55 + text.R * 0.45),
        (int)Math.Round(bright.G * 0.55 + text.G * 0.45),
        (int)Math.Round(bright.B * 0.55 + text.B * 0.45));

    /// <summary>
    /// Pre-composites the suite-standard wordmark prefix color (80% primary text
    /// over 20% surface background) as an opaque color because GDI
    /// <see cref="TextRenderer"/> ignores alpha channels.
    /// </summary>
    public static Color PrefixColor(Color text, Color surface) => Color.FromArgb(
        255,
        (int)Math.Round(text.R * 0.80 + surface.R * 0.20),
        (int)Math.Round(text.G * 0.80 + surface.G * 0.20),
        (int)Math.Round(text.B * 0.80 + surface.B * 0.20));

    /// <summary>
    /// Computes the translucent wordmark prefix color (primary text at 80% alpha)
    /// for callers that composite with alpha-aware drawing APIs.
    /// </summary>
    public static Color PrefixAlphaColor(Color text) => Color.FromArgb(0xCC, text.R, text.G, text.B);

    private static BrandPalette P(string baseHex, string midHex, string brightHex, string tabHex, string lineHex) =>
        new(Theme.FromHex(baseHex), Theme.FromHex(midHex), Theme.FromHex(brightHex), Theme.FromHex(tabHex), Theme.FromHex(lineHex));
}
