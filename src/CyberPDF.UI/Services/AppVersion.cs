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
        if (ver is not null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}");
        }
        var informational = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var plus = informational.IndexOf('+');
            return plus >= 0 ? informational[..plus] : informational;
        }
        // Only reachable if the build metadata is stripped entirely; avoid
        // claiming a specific historical release number.
        return "0.0.0";
    }
}
