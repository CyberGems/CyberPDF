namespace CyberPDF.Common.Shell;

/// <summary>
/// Shared tray flyout metrics. Keeping them outside the WinForms control lets
/// the pure tests verify that command rows always leave room for their labels.
/// </summary>
public static class TrayMenuMetrics
{
    /// <summary>Width of the main floating tray card.</summary>
    public const int CardWidth = 268;

    /// <summary>Horizontal inner padding on both sides of the card.</summary>
    public const int CardPadding = 8;

    /// <summary>Width assigned to every row inside the card.</summary>
    public const int RowWidth = CardWidth - CardPadding * 2;

    /// <summary>Where command labels start, after the icon glyph.</summary>
    public const int CommandTextX = 34;

    /// <summary>Space kept for a submenu chevron.</summary>
    public const int ArrowReserve = 22;

    /// <summary>Space kept at the end of a normal command row.</summary>
    public const int CommandReserve = 12;

    /// <summary>Gap between the main tray card and an open side-by-side flyout.</summary>
    public const int FlyoutGap = 6;

    /// <summary>Width of the Help flyout card.</summary>
    public const int HelpFlyoutWidth = 246;

    /// <summary>Width of the Recents flyout card.</summary>
    public const int RecentsFlyoutWidth = 268;

    /// <summary>Width of the Suite flyout card.</summary>
    public const int SuiteFlyoutWidth = 264;

    /// <summary>Text width available to a command row.</summary>
    public static int CommandTextWidth(bool hasSubMenu)
        => RowWidth - CommandTextX - (hasSubMenu ? ArrowReserve : CommandReserve);
}
