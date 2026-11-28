namespace CyberPDF.Common.Shell;

/// <summary>
/// Small formatting helpers shared by the tray menu renderer. Keeping them
/// pure lets the flyout's typography be checked without a UI test.
/// </summary>
public static class TrayMenuText
{
    /// <summary>CSS-style uppercase group label, trimmed of stray whitespace.</summary>
    public static string SectionLabel(string? text)
        => text?.Trim().ToUpperInvariant() ?? string.Empty;

    /// <summary>
    /// Splits the version header into its product name and version suffix so
    /// the renderer can tint them differently, as the web tray menu does.
    /// </summary>
    public static (string Name, string Version) SplitVersionHeader(string? text)
    {
        var value = text?.Trim() ?? string.Empty;
        var marker = value.LastIndexOf(" v", StringComparison.Ordinal);
        if (marker <= 0 || marker + 2 >= value.Length)
        {
            return (value, string.Empty);
        }
        return (value[..marker], value[marker..].TrimStart());
    }
}
