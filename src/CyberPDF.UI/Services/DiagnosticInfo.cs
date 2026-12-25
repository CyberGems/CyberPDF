using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Services;

/// <summary>
/// Shared diagnostic summary copied by the About dialog, the tray Help flyout,
/// and the in-app More &gt; Help menu.
/// </summary>
internal static class DiagnosticInfo
{
    public static string Format()
        => string.Join(
            Environment.NewLine,
            [
                $"CyberPDF {AppVersion.Format()}",
                $".NET: {Environment.Version}",
                $"OS: {Environment.OSVersion.VersionString} ({RuntimeInformation.OSArchitecture})",
                $"Locale: {Strings.Current.NativeName} ({Strings.Current.Code})",
                $"Theme: {Theme.CurrentTheme}",
                "Renderer: PDFium",
            ]);

    public static bool CopyToClipboard()
    {
        try
        {
            Clipboard.SetText(Format());
            return true;
        }
        catch (ExternalException)
        {
            // Clipboard held by another process; skip without interrupting.
            return false;
        }
    }
}
