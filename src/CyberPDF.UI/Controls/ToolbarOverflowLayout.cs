namespace CyberPDF.UI.Controls;

internal readonly record struct ToolbarLayoutItem(int OuterWidth, bool IsSeparator);

internal sealed record ToolbarOverflowPlan(bool[] VisibleFlags, bool HasOverflow, int[] OverflowIndices);

/// <summary>
/// Pure width-budget calculation for responsive toolbar overflow. Keeps items
/// visible left-to-right until they no longer fit beside the overflow trigger,
/// omits dangling separators from the visible strip, and preserves only
/// interior separators inside the overflow menu.
/// </summary>
internal static class ToolbarOverflowLayout
{
    public static ToolbarOverflowPlan Compute(
        IReadOnlyList<ToolbarLayoutItem> items,
        int availableWidth,
        int overflowButtonWidth)
    {
        var count = items.Count;
        if (count == 0)
        {
            return new ToolbarOverflowPlan([], false, []);
        }

        var visible = new bool[count];
        var total = 0;
        for (var i = 0; i < count; i++)
        {
            total += Math.Max(0, items[i].OuterWidth);
        }

        if (total <= availableWidth)
        {
            Array.Fill(visible, true);
            return new ToolbarOverflowPlan(visible, false, []);
        }

        var budget = Math.Max(0, availableWidth - Math.Max(0, overflowButtonWidth));
        var usedWidth = 0;
        var overflowStarted = false;
        int? pendingSepIndex = null;
        var pendingSepWidth = 0;

        for (var i = 0; i < count; i++)
        {
            var item = items[i];
            var width = Math.Max(0, item.OuterWidth);
            if (item.IsSeparator)
            {
                if (!overflowStarted)
                {
                    pendingSepIndex = i;
                    pendingSepWidth = width;
                }
                continue;
            }

            var needed = (pendingSepIndex.HasValue ? pendingSepWidth : 0) + width;
            if (!overflowStarted && usedWidth + needed <= budget)
            {
                if (pendingSepIndex.HasValue)
                {
                    visible[pendingSepIndex.Value] = true;
                }
                visible[i] = true;
                usedWidth += needed;
                pendingSepIndex = null;
                pendingSepWidth = 0;
            }
            else
            {
                overflowStarted = true;
                pendingSepIndex = null;
                pendingSepWidth = 0;
            }
        }

        // Collect hidden actions and only separators that sit between two
        // hidden actions (no leading, trailing, or consecutive separators).
        var firstHiddenAction = -1;
        for (var i = 0; i < count; i++)
        {
            if (!visible[i] && !items[i].IsSeparator)
            {
                firstHiddenAction = i;
                break;
            }
        }

        if (firstHiddenAction < 0)
        {
            // Only trailing separators failed to fit; hide them without
            // showing an empty overflow button.
            return new ToolbarOverflowPlan(visible, false, []);
        }

        var overflow = new List<int>(count - firstHiddenAction);
        int? pendingOverflowSep = null;
        var hasEmittedAction = false;
        for (var i = firstHiddenAction; i < count; i++)
        {
            if (visible[i])
            {
                continue;
            }

            if (items[i].IsSeparator)
            {
                if (hasEmittedAction)
                {
                    pendingOverflowSep = i;
                }
                continue;
            }

            if (pendingOverflowSep.HasValue)
            {
                overflow.Add(pendingOverflowSep.Value);
                pendingOverflowSep = null;
            }
            overflow.Add(i);
            hasEmittedAction = true;
        }

        return new ToolbarOverflowPlan(visible, overflow.Count > 0, overflow.ToArray());
    }
}
