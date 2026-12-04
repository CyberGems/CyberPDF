namespace CyberPDF.Common.Shell;

/// <summary>
/// Keeps the main tray card and side-by-side flyouts inside the monitor's working area.
/// </summary>
public static class TrayMenuPosition
{
    /// <summary>
    /// Returns the popup origin closest to the cursor that still leaves the
    /// whole menu visible. A menu larger than the working area is centred
    /// instead of being pinned off-screen.
    /// </summary>
    public static (int Left, int Top) Clamp(
        int cursorX,
        int cursorY,
        int width,
        int height,
        int workLeft,
        int workTop,
        int workRight,
        int workBottom)
    {
        if (width <= 0 || height <= 0 || workRight <= workLeft || workBottom <= workTop)
        {
            return (cursorX, cursorY);
        }

        var maxLeft = workRight - width;
        var left = maxLeft < workLeft
            ? workLeft + Math.Max(0, (workRight - workLeft - width) / 2)
            : Math.Clamp(cursorX, workLeft, maxLeft);

        var maxTop = workBottom - height;
        var top = maxTop < workTop
            ? workTop + Math.Max(0, (workBottom - workTop - height) / 2)
            : Math.Clamp(cursorY, workTop, maxTop);

        return (left, top);
    }

    /// <summary>
    /// Positions a side-by-side submenu flyout beside the main card, preferring
    /// left placement when the card sits in the right half of the working area
    /// and aligning vertically with the card edge closest to the taskbar.
    /// </summary>
    public static (int Left, int Top, bool OpensLeft) PlaceFlyout(
        int cardLeft,
        int cardTop,
        int cardWidth,
        int cardHeight,
        int flyoutWidth,
        int flyoutHeight,
        int gap,
        int workLeft,
        int workTop,
        int workRight,
        int workBottom)
    {
        var leftCandidate = cardLeft - gap - flyoutWidth;
        var rightCandidate = cardLeft + cardWidth + gap;
        var leftFits = leftCandidate >= workLeft;
        var rightFits = rightCandidate + flyoutWidth <= workRight;

        var cardCenterX = cardLeft + cardWidth / 2;
        var workCenterX = workLeft + (workRight - workLeft) / 2;
        var preferLeft = cardCenterX >= workCenterX;

        bool opensLeft;
        int left;
        if (preferLeft)
        {
            if (leftFits || !rightFits)
            {
                opensLeft = true;
                left = leftFits ? leftCandidate : Math.Clamp(leftCandidate, workLeft, Math.Max(workLeft, workRight - flyoutWidth));
            }
            else
            {
                opensLeft = false;
                left = rightCandidate;
            }
        }
        else
        {
            if (rightFits || !leftFits)
            {
                opensLeft = false;
                left = rightFits ? rightCandidate : Math.Clamp(rightCandidate, workLeft, Math.Max(workLeft, workRight - flyoutWidth));
            }
            else
            {
                opensLeft = true;
                left = leftCandidate;
            }
        }

        // Align bottom edges by default (bottom taskbar); switch to top-aligned if near top taskbar.
        var spaceAbove = cardTop - workTop;
        var spaceBelow = workBottom - (cardTop + cardHeight);
        var alignTop = spaceAbove < spaceBelow;

        var rawTop = alignTop ? cardTop : cardTop + cardHeight - flyoutHeight;
        var maxTop = Math.Max(workTop, workBottom - flyoutHeight);
        var top = Math.Clamp(rawTop, workTop, maxTop);

        return (left, top, opensLeft);
    }
}
