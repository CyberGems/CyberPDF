using System.Text;

namespace CyberPDF.Common.Shell;

/// <summary>
/// Formats the system tray tooltip according to the suite convention:
/// <c>CyberPDF</c> or <c>CyberPDF · &lt;segment&gt;</c>, capped at 63
/// characters with a trailing ellipsis so Windows never truncates mid-word.
/// </summary>
public static class TrayTooltipFormatter
{
    public const string AppName = "CyberPDF";
    public const int MaxLength = 63;

    public static string Format(string? segment = null)
    {
        var clean = segment?.Trim();
        if (string.IsNullOrEmpty(clean))
        {
            return AppName;
        }

        var full = $"CyberPDF · {clean}";
        if (full.Length <= MaxLength)
        {
            return full;
        }

        // Truncate on rune boundaries: cutting by UTF-16 code units can split
        // a surrogate pair and leave a broken glyph in the tooltip. One unit
        // is reserved for the ellipsis, and the result still fits MaxLength
        // UTF-16 units.
        var builder = new StringBuilder(MaxLength);
        var budget = MaxLength - 1;
        var units = 0;
        foreach (var rune in full.EnumerateRunes())
        {
            var length = rune.Utf16SequenceLength;
            if (units + length > budget)
            {
                break;
            }
            builder.Append(rune.ToString());
            units += length;
        }
        builder.Append('…');
        return builder.ToString();
    }
}
