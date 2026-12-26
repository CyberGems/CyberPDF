namespace CyberPDF.Common.Shell;

/// <summary>
/// Pure helper methods for building and matching Windows <c>.pdf</c> shell
/// association values so formatting and matching rules can be unit-tested
/// without touching the live user registry.
/// </summary>
public static class PdfAssociationHelper
{
    public const string ProgId = "CyberPDF.Document";
    public const string LegacyMergeShellSubkey = @"Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.Merge";
    public const string OpenShellSubkey = @"Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open";
    public const string MergeShellSubkey = @"Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge";
    public const int CommandFlagSeparatorBefore = 0x20;
    public const int CommandFlagSeparatorAfter = 0x40;

    public static string NormalizeExecutablePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var trimmed = path.Trim().Trim('"');
        try
        {
            return Path.GetFullPath(trimmed);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return trimmed;
        }
    }

    public static string BuildOpenCommand(string executablePath)
        => $"\"{NormalizeExecutablePath(executablePath)}\" \"%1\"";

    public static string BuildMergeCommand(string executablePath)
        => $"\"{NormalizeExecutablePath(executablePath)}\" --merge \"%1\"";

    public static string BuildDefaultIconValue(string executablePath)
        => $"\"{NormalizeExecutablePath(executablePath)}\",0";

    public static bool MatchesDefaultHandler(
        string? queriedProgId,
        string? queriedExe,
        string? userChoiceProgId,
        string? queriedCommand,
        string? currentExePath)
    {
        if (string.Equals(queriedProgId?.Trim(), ProgId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var currentExe = NormalizeExecutablePath(currentExePath);
        var associatedExe = NormalizeExecutablePath(queriedExe);
        if (!string.IsNullOrEmpty(currentExe) &&
            string.Equals(associatedExe, currentExe, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(userChoiceProgId))
        {
            return string.Equals(userChoiceProgId.Trim(), ProgId, StringComparison.OrdinalIgnoreCase);
        }

        // The command branch exists for callers that report only the full
        // command line. Take its executable token, quoted or not, and compare
        // paths exactly: a substring match accepts any command that merely
        // contains the current path inside a longer one, such as a backup
        // folder named after the executable.
        if (!string.IsNullOrEmpty(currentExe) &&
            !string.IsNullOrWhiteSpace(queriedCommand) &&
            string.Equals(
                NormalizeExecutablePath(ExtractCommandExecutable(queriedCommand!)),
                currentExe,
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static readonly char[] TokenSeparators = { ' ', '\t' };

    /// <summary>The first token of a command line: the quoted part or up to whitespace.</summary>
    private static string ExtractCommandExecutable(string command)
    {
        var trimmed = command.TrimStart();
        if (trimmed.StartsWith('"'))
        {
            var end = trimmed.IndexOf('"', 1);
            return end > 1 ? trimmed[1..end] : trimmed[1..];
        }

        var space = trimmed.IndexOfAny(TokenSeparators);
        return space < 0 ? trimmed : trimmed[..space];
    }
}
