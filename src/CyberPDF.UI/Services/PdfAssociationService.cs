using System.Diagnostics;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Shell;
using Microsoft.Win32;

namespace CyberPDF.UI.Services;

public enum DefaultPdfResult
{
    IsNowDefault,
    OpenedWindowsSettings,
    Failed,
}

/// <summary>
/// Registers CyberPDF per-user in the Windows registry (HKCU, no elevation
/// needed) and checks whether it is the active default handler for <c>.pdf</c>.
/// On Windows 10 and 11, switching away from another reader's locked UserChoice
/// requires user confirmation in Windows Default Apps, so this service registers
/// Capabilities and opens the Settings page directly when needed.
/// </summary>
public static class PdfAssociationService
{
    public const string ProgId = PdfAssociationHelper.ProgId;
    private const string RegisteredAppName = "CyberPDF";
    private const string CapabilitiesSubkey = @"Software\CyberGems\CyberPDF\Capabilities";

    private const uint AssocfNone = 0;
    private const int AssocstrCommand = 1;
    private const int AssocstrExecutable = 2;
    private const int AssocstrProgId = 20;
    private const uint ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;

    /// <summary>
    /// True when Windows currently resolves <c>.pdf</c> open commands to
    /// CyberPDF's ProgID or to the running executable.
    /// </summary>
    public static bool IsDefaultPdfHandler()
    {
        try
        {
            return PdfAssociationHelper.MatchesDefaultHandler(
                QueryAssociation(AssocstrProgId),
                QueryAssociation(AssocstrExecutable),
                ReadUserChoiceProgId(),
                QueryAssociation(AssocstrCommand),
                Environment.ProcessPath);
        }
        catch (Exception ex) when (ex is SystemException or UnauthorizedAccessException)
        {
            Core.Diagnostics.AppLog.Warn($"Default PDF query failed: {ex.Message}");
        }

        return false;
    }

    /// <summary>
    /// Writes per-user ProgID, application capability metadata, and fallback
    /// <c>.pdf</c> association keys under <c>HKCU</c>.
    /// </summary>
    public static void RegisterCurrentExecutable(string? executablePath = null, bool claimFallbackClass = true)
    {
        var exePath = PdfAssociationHelper.NormalizeExecutablePath(executablePath ?? Environment.ProcessPath);
        if (string.IsNullOrEmpty(exePath))
        {
            return;
        }

        var exeName = Path.GetFileName(exePath);
        var openCommand = PdfAssociationHelper.BuildOpenCommand(exePath);
        var defaultIconValue = PdfAssociationHelper.BuildDefaultIconValue(exePath);

        using (var progIdKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
        {
            progIdKey?.SetValue(string.Empty, Strings.Get("DefaultPdfTypeName"));
            progIdKey?.SetValue("FriendlyTypeName", Strings.Get("DefaultPdfTypeName"));

            using var defaultIcon = progIdKey?.CreateSubKey("DefaultIcon");
            defaultIcon?.SetValue(string.Empty, defaultIconValue);

            using var appMeta = progIdKey?.CreateSubKey("Application");
            appMeta?.SetValue("ApplicationName", "CyberPDF");
            appMeta?.SetValue("ApplicationDescription", Strings.Get("DefaultPdfDescription"));

            using var cmd = progIdKey?.CreateSubKey(@"shell\open\command");
            cmd?.SetValue(string.Empty, openCommand);
        }

        using (var appKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\Applications\{exeName}"))
        {
            appKey?.SetValue("FriendlyAppName", "CyberPDF");
            using var supported = appKey?.CreateSubKey("SupportedTypes");
            supported?.SetValue(".pdf", string.Empty);
            using var cmd = appKey?.CreateSubKey(@"shell\open\command");
            cmd?.SetValue(string.Empty, openCommand);
        }

        using (var pdfKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.pdf"))
        {
            if (claimFallbackClass)
            {
                pdfKey?.SetValue(string.Empty, ProgId);
            }
            using var openWith = pdfKey?.CreateSubKey("OpenWithProgids");
            openWith?.SetValue(ProgId, string.Empty);
        }

        using (var capKey = Registry.CurrentUser.CreateSubKey(CapabilitiesSubkey))
        {
            capKey?.SetValue("ApplicationName", "CyberPDF");
            capKey?.SetValue("ApplicationDescription", Strings.Get("DefaultPdfDescription"));
            using var assocs = capKey?.CreateSubKey("FileAssociations");
            assocs?.SetValue(".pdf", ProgId);
        }

        using (var regApps = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
        {
            regApps?.SetValue(RegisteredAppName, CapabilitiesSubkey);
        }

        RegisterExplorerContextMenuVerbs(exePath);

        SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// Registers or refreshes the grouped localized Windows Explorer context
    /// menu verbs (<c>Open with CyberPDF</c> and <c>Merge with CyberPDF</c>)
    /// under HKCU with separator markers. Skips non-app hosts such as
    /// <c>testhost.exe</c> so automated tests never touch the user's registry.
    /// </summary>
    public static void RegisterExplorerContextMenuVerbs(string? executablePath = null)
    {
        var exePath = PdfAssociationHelper.NormalizeExecutablePath(executablePath ?? Environment.ProcessPath);
        if (string.IsNullOrEmpty(exePath)
            || !string.Equals(Path.GetFileName(exePath), "CyberPDF.exe", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Remove the legacy single-verb key so Explorer never shows duplicates.
        Registry.CurrentUser.DeleteSubKeyTree(PdfAssociationHelper.LegacyMergeShellSubkey, throwOnMissingSubKey: false);

        var iconValue = PdfAssociationHelper.BuildDefaultIconValue(exePath);

        var openLabel = Strings.Get("ExplorerOpenPdf");
        using (var openKey = Registry.CurrentUser.CreateSubKey(PdfAssociationHelper.OpenShellSubkey))
        {
            openKey?.SetValue(string.Empty, openLabel);
            openKey?.SetValue("MUIVerb", openLabel);
            openKey?.SetValue("Icon", iconValue);
            openKey?.SetValue("MultiSelectModel", "Player");
            openKey?.SetValue("SeparatorBefore", string.Empty, RegistryValueKind.String);
            openKey?.SetValue("CommandFlags", PdfAssociationHelper.CommandFlagSeparatorBefore, RegistryValueKind.DWord);

            using var cmdKey = openKey?.CreateSubKey("command");
            cmdKey?.SetValue(string.Empty, PdfAssociationHelper.BuildOpenCommand(exePath));
        }

        var mergeLabel = Strings.Get("ExplorerMergePdf");
        using (var mergeKey = Registry.CurrentUser.CreateSubKey(PdfAssociationHelper.MergeShellSubkey))
        {
            mergeKey?.SetValue(string.Empty, mergeLabel);
            mergeKey?.SetValue("MUIVerb", mergeLabel);
            mergeKey?.SetValue("Icon", iconValue);
            mergeKey?.SetValue("MultiSelectModel", "Player");
            mergeKey?.SetValue("SeparatorAfter", string.Empty, RegistryValueKind.String);
            mergeKey?.SetValue("CommandFlags", PdfAssociationHelper.CommandFlagSeparatorAfter, RegistryValueKind.DWord);

            using var cmdKey = mergeKey?.CreateSubKey("command");
            cmdKey?.SetValue(string.Empty, PdfAssociationHelper.BuildMergeCommand(exePath));
        }

        SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// Ensures CyberPDF is registered for <c>.pdf</c>. If Windows already
    /// gives priority to another handler via UserChoice, opens Windows Default
    /// Apps so the user can confirm CyberPDF directly.
    /// </summary>
    public static DefaultPdfResult SetAsDefaultPdfHandler()
    {
        try
        {
            RegisterCurrentExecutable(claimFallbackClass: true);
            if (IsDefaultPdfHandler())
            {
                return DefaultPdfResult.IsNowDefault;
            }

            if (TryLaunchSettings("ms-settings:defaultapps?registeredAppUser=CyberPDF")
                || TryLaunchSettings("ms-settings:defaultapps"))
            {
                return DefaultPdfResult.OpenedWindowsSettings;
            }
        }
        catch (Exception ex) when (ex is SystemException or UnauthorizedAccessException)
        {
            Core.Diagnostics.AppLog.Warn($"Default PDF setup failed: {ex.Message}");
        }

        return DefaultPdfResult.Failed;
    }

    private static bool TryLaunchSettings(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            return true;
        }
        catch (SystemException)
        {
            return false;
        }
    }

    private static string? ReadUserChoiceProgId()
    {
        using var key = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.pdf\UserChoice");
        return key?.GetValue("ProgId") as string;
    }

    private static string QueryAssociation(int strType)
    {
        uint size = 0;
        _ = AssocQueryString(AssocfNone, strType, ".pdf", "open", null, ref size);
        if (size <= 1 || size > 4096)
        {
            return string.Empty;
        }

        var buffer = new char[size];
        var hr = AssocQueryString(AssocfNone, strType, ".pdf", "open", buffer, ref size);
        if (hr < 0 || size == 0)
        {
            return string.Empty;
        }

        var length = (int)Math.Min(size, (uint)buffer.Length);
        return new string(buffer, 0, length).TrimEnd('\0');
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(
        uint flags,
        int str,
        string pszAssoc,
        string? pszExtra,
        [Out] char[]? pszOut,
        ref uint pcchOut);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
