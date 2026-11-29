using System.Globalization;
using System.Reflection;

namespace CyberPDF.UI.Services;

/// <summary>
/// Single source for the displayed application version. AGENTS lists UI display
/// strings as version locations, so every surface (tray header, About, Settings
/// footer) reads from here instead of duplicating the format and its fallback.
/// </summary>
public static class AppVersion
{
    public static string Format()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        return ver is null
            ? "0.1.0"
            : string.Create(CultureInfo.InvariantCulture, $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}");
    }
}
