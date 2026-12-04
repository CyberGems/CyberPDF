using System.Globalization;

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
    /// File name to show for a recent document. The tray rows carry no numeric
    /// prefix, so this is the whole label; blank paths produce an empty string.
    /// </summary>
    public static string RecentFileName(string? path)
    {
        var value = path?.Trim();
        return string.IsNullOrEmpty(value) ? string.Empty : Path.GetFileName(value);
    }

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

    /// <summary>
    /// Formats a suite pitch string (e.g. "CyberClock: clock, calendar and timers")
    /// into a clean secondary line ("Clock, calendar and timers") for the Suite flyout.
    /// </summary>
    public static string SuiteDescription(string? fullPitch)
    {
        if (string.IsNullOrWhiteSpace(fullPitch))
        {
            return string.Empty;
        }

        var trimmed = fullPitch.Trim();
        var colonIndex = trimmed.IndexOf(':');
        if (colonIndex > 0 && colonIndex < 24 && trimmed[..colonIndex].StartsWith("Cyber", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[(colonIndex + 1)..].TrimStart();
        }
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }
        return char.ToUpper(trimmed[0], CultureInfo.CurrentCulture) + trimmed[1..];
    }
}
