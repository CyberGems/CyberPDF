namespace CyberPDF.Common.Shell;

/// <summary>
/// Keeps a tray flyout inside the monitor's working area. WinForms already
/// flips a ContextMenuStrip near a screen edge, but clamping the origin here
/// makes the behaviour explicit and verifiable without driving the UI.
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
}
