namespace CyberPDF.UI.Controls;

/// <summary>
/// Shared geometry helper for revealing partially clipped document tabs on hover.
/// </summary>
public static class TabStripHoverReveal
{
    public const int HoverRevealDelayMs = 140;
    public const int DefaultPadding = 4;
    public const int ClipTolerance = 1;
    public const int MoveThreshold = 3;

    /// <summary>
    /// Computes the minimal horizontal scroll delta needed to bring a partially
    /// clipped tab fully inside the visible viewport. Returns <c>0</c> when the
    /// tab already fits or overflows both edges at once.
    /// </summary>
    public static int ComputeClippedTabScrollDelta(
        int tabLeft,
        int tabRight,
        int stripLeft,
        int stripRight,
        int padding = DefaultPadding)
    {
        int tabWidth = tabRight - tabLeft;
        int stripWidth = stripRight - stripLeft;
        if (tabWidth <= 0 || stripWidth <= 0)
        {
            return 0;
        }

        bool clippedRight = tabRight > stripRight + ClipTolerance;
        bool clippedLeft = tabLeft < stripLeft - ClipTolerance;
        if (clippedLeft == clippedRight)
        {
            return 0;
        }

        int effectivePadding = Math.Max(0, Math.Min(padding, (stripWidth - tabWidth) / 2));
        if (clippedRight)
        {
            return tabRight - stripRight + effectivePadding;
        }

        return tabLeft - stripLeft - effectivePadding;
    }
}
