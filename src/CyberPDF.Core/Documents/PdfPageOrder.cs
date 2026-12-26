namespace CyberPDF.Core.Documents;

/// <summary>
/// Pure page-index helpers for reordering a single PDF document's pages and
/// keeping associated bookmarks and highlights aligned with the moved page.
/// </summary>
public static class PdfPageOrder
{
    public static int[] BuildReorderedIndices(int pageCount, int fromIndex, int toIndex)
    {
        if (pageCount <= 0)
        {
            return [];
        }
        if ((uint)fromIndex >= (uint)pageCount || (uint)toIndex >= (uint)pageCount)
        {
            throw new ArgumentOutOfRangeException(
                (uint)fromIndex >= (uint)pageCount ? nameof(fromIndex) : nameof(toIndex),
                "Page indices must be within the document's page count.");
        }

        var list = new List<int>(pageCount);
        for (var i = 0; i < pageCount; i++)
        {
            list.Add(i);
        }

        if (fromIndex != toIndex)
        {
            var moving = list[fromIndex];
            list.RemoveAt(fromIndex);
            list.Insert(toIndex, moving);
        }

        return list.ToArray();
    }

    public static string ToPdfiumPageRange(IReadOnlyList<int> zeroBasedOrder)
    {
        ArgumentNullException.ThrowIfNull(zeroBasedOrder);
        if (zeroBasedOrder.Count == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        var runStart = zeroBasedOrder[0];
        var runEnd = runStart;

        for (var i = 1; i < zeroBasedOrder.Count; i++)
        {
            var page = zeroBasedOrder[i];
            if (page == runEnd + 1)
            {
                runEnd = page;
                continue;
            }
            AppendRun(parts, runStart, runEnd);
            runStart = page;
            runEnd = page;
        }
        AppendRun(parts, runStart, runEnd);

        return string.Join(',', parts);
    }

    public static int MapPageIndex(int oldIndex, int fromIndex, int toIndex)
    {
        if (oldIndex < 0 || fromIndex == toIndex)
        {
            return oldIndex;
        }
        if (oldIndex == fromIndex)
        {
            return toIndex;
        }
        if (fromIndex < toIndex && oldIndex > fromIndex && oldIndex <= toIndex)
        {
            return oldIndex - 1;
        }
        if (fromIndex > toIndex && oldIndex >= toIndex && oldIndex < fromIndex)
        {
            return oldIndex + 1;
        }
        return oldIndex;
    }

    public static int[] BuildWithoutPage(int pageCount, int removeIndex)
    {
        if (pageCount <= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageCount), "A document must keep at least one page.");
        }
        if ((uint)removeIndex >= (uint)pageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(removeIndex), "Page index must be within the document's page count.");
        }

        var result = new int[pageCount - 1];
        var write = 0;
        for (var i = 0; i < pageCount; i++)
        {
            if (i == removeIndex)
            {
                continue;
            }
            result[write++] = i;
        }
        return result;
    }

    /// <summary>
    /// Maps a page index after removing <paramref name="removedIndex"/>.
    /// Returns <c>-1</c> when the entry belonged to the removed page.
    /// </summary>
    public static int MapPageIndexAfterDelete(int oldIndex, int removedIndex)
    {
        if (oldIndex < 0)
        {
            return oldIndex;
        }
        if (oldIndex == removedIndex)
        {
            return -1;
        }
        return oldIndex > removedIndex ? oldIndex - 1 : oldIndex;
    }

    private static void AppendRun(List<string> parts, int startZeroBased, int endZeroBased)
    {
        var start = startZeroBased + 1;
        var end = endZeroBased + 1;
        parts.Add(start == end
            ? start.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{start}-{end}"));
    }
}
