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

        var trimmed = path.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            trimmed = trimmed[1..^1].Trim();
        }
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

    /// <summary>
    /// Evaluates the effective <c>.pdf</c> handler. Precedence mirrors Windows:
    /// an explicit <paramref name="userChoiceProgId"/> wins, and anything other
    /// than CyberPDF's ProgID means another reader is pinned. When the choice
    /// is ours, a supplied command line must still resolve to
    /// <paramref name="currentExePath"/> so a stale ProgID pointing at another
    /// executable is not reported as default. Without a UserChoice the usual
    /// ProgID, executable and command tokens are checked in order.
    /// </summary>
    public static bool MatchesDefaultHandler(
        string? queriedProgId,
        string? queriedExe,
        string? userChoiceProgId,
        string? queriedCommand,
        string? currentExePath)
    {
        var currentExe = NormalizeExecutablePath(currentExePath);
        var hasUserChoice = !string.IsNullOrWhiteSpace(userChoiceProgId);
        if (hasUserChoice
            && !string.Equals(userChoiceProgId!.Trim(), ProgId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // A command line is only available from some callers; when both sides
        // exist, require the executable token to be this binary. This covers
        // both the UserChoice branch and the fallback branch and rejects a
        // different executable whose path merely contains this one.
        if (!string.IsNullOrEmpty(currentExe) && !string.IsNullOrWhiteSpace(queriedCommand))
        {
            if (!string.Equals(
                    NormalizeExecutablePath(ExtractCommandExecutable(queriedCommand!)),
                    currentExe,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (string.Equals(queriedProgId?.Trim(), ProgId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var associatedExe = NormalizeExecutablePath(queriedExe);
        if (!string.IsNullOrEmpty(currentExe) &&
            string.Equals(associatedExe, currentExe, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (hasUserChoice)
        {
            // Our ProgID is pinned and no available evidence contradicts it.
            return true;
        }

        if (!string.IsNullOrEmpty(currentExe) && !string.IsNullOrWhiteSpace(queriedCommand))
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
