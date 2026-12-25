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

    /// <summary>Leading gap before the icon slot inside a row.</summary>
    public const int IconInset = 10;

    /// <summary>Width of the icon column in command rows.</summary>
    public const int IconSlotWidth = 18;

    /// <summary>Glyph size drawn inside the icon slot.</summary>
    public const int IconGlyphSize = 15;

    /// <summary>Where command labels start, after the icon slot.</summary>
    public const int CommandTextX = 38;

    /// <summary>Height of a command row in the main card.</summary>
    public const int CommandRowHeight = 33;

    /// <summary>Height of a command row in flyout submenus.</summary>
    public const int FlyoutRowHeight = 31;

    /// <summary>Height of a section caption row (uppercase kicker).</summary>
    public const int SectionRowHeight = 22;

    /// <summary>Height of a header row (brand tile, wordmark, version badge, close).</summary>
    public const int HeaderRowHeight = 42;

    /// <summary>Height of the status card inside the main tray card.</summary>
    public const int StatusRowHeight = 32;

    /// <summary>Height of a horizontal separator row.</summary>
    public const int SeparatorHeight = 11;

    /// <summary>Space kept for a submenu chevron.</summary>
    public const int ArrowReserve = 22;

    /// <summary>Space kept at the end of a normal command row.</summary>
    public const int CommandReserve = 12;

    /// <summary>Gap between the main tray card and an open side-by-side flyout.</summary>
    public const int FlyoutGap = 3;

    /// <summary>Minimum width of the Help flyout card (auto-grows per locale).</summary>
    public const int HelpFlyoutWidth = 248;

    /// <summary>Width of the Recents flyout card.</summary>
    public const int RecentsFlyoutWidth = 268;

    /// <summary>Width of the Suite flyout card.</summary>
    public const int SuiteFlyoutWidth = 268;

    /// <summary>Text width available to a command row.</summary>
    public static int CommandTextWidth(bool hasSubMenu)
        => RowWidth - CommandTextX - (hasSubMenu ? ArrowReserve : CommandReserve);
}
