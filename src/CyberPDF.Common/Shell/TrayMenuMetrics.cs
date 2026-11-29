namespace CyberPDF.Common.Shell;

/// <summary>
/// Shared tray flyout metrics. Keeping them outside the WinForms control lets
/// the pure tests verify that command rows always leave room for their labels.
/// </summary>
public static class TrayMenuMetrics
{
    /// <summary>Width of the flyout card, matching the CyberWall menu card.</summary>
    public const int CardWidth = 400;

    /// <summary>Inner padding on both sides of the card.</summary>
    public const int CardPadding = 10;

    /// <summary>Width assigned to every row inside the card.</summary>
    public const int RowWidth = CardWidth - CardPadding * 2;

    /// <summary>Where command labels start, after the icon tile.</summary>
    public const int CommandTextX = 38;

    /// <summary>Space kept for a submenu arrow.</summary>
    public const int ArrowReserve = 24;

    /// <summary>Space kept at the end of a normal command row.</summary>
    public const int CommandReserve = 12;

    /// <summary>Text width available to a command row.</summary>
    public static int CommandTextWidth(bool hasSubMenu)
        => RowWidth - CommandTextX - (hasSubMenu ? ArrowReserve : CommandReserve);
}
