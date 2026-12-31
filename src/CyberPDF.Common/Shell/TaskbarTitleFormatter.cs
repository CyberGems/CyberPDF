namespace CyberPDF.Common.Shell;

/// <summary>
/// Formats the Windows taskbar title according to the suite convention:
/// <c>CyberPDF</c> when there is no context, otherwise
/// <c>CyberPDF · &lt;context&gt;</c> with the app name always first and a
/// trailing <c>*</c> only when the active document has unsaved changes.
/// </summary>
public static class TaskbarTitleFormatter
{
    public static string Format(string? context, bool unsaved = false)
    {
        var clean = context?.Trim();
        if (string.IsNullOrEmpty(clean))
        {
            return TrayTooltipFormatter.AppName;
        }
        return $"{TrayTooltipFormatter.AppName} · {clean}{(unsaved ? "*" : "")}";
    }
}
