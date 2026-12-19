namespace DynamicDave.Umbraco.ListNavigator.Jump;

public static class JumpSearch
{
    /// <summary>
    /// Binary search for the first item that is not before the target in the list's sort order,
    /// and the page that holds it.
    /// </summary>
    public static async Task<JumpResult> FindAsync(
        IListProbe probe, JumpTarget target, bool descending, int pageSize, CancellationToken ct)
    {
        if (pageSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        }

        var first = await probe.ReadAsync(0, ct);
        var total = first.Total;
        if (total <= 0)
        {
            return new JumpResult(1, 0, 0);
        }

        long lo = 0;
        long hi = total;
        while (lo < hi)
        {
            ct.ThrowIfCancellationRequested();
            var mid = lo + (hi - lo) / 2;
            var item = (await probe.ReadAsync((int)mid, ct)).Item;
            if (item is not null && IsBefore(item, target, descending))
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return FromIndex(lo, total, pageSize);
    }

    /// <summary>
    /// The page of the target in a list that is in memory, in list order. The first item that belongs to the target
    /// (a name in the letter's bucket, a date in the month) wins: the database's collation does not always sort the
    /// buckets in A–Z order (Æ/Ø/Å after Z in a Danish collation, lowercase after Z under a binary one), so the binary
    /// search could land far from the letter. Only when no item belongs to the target does it fall back to the binary
    /// search, which lands next to where the target would be.
    /// </summary>
    public static JumpResult FindInList(IReadOnlyList<ListProbeItem> items, JumpTarget target, bool descending, int pageSize)
    {
        if (pageSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (Belongs(items[i], target))
            {
                return FromIndex(i, items.Count, pageSize);
            }
        }

        // A list read from the search index (Umbraco 19, filtered) is in the index's order, which need not be the
        // requested direction: for a month the direction is taken from the dates themselves.
        if (target is MonthTarget && DatesDescending(items) is { } actual)
        {
            descending = actual;
        }

        long lo = 0;
        long hi = items.Count;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (IsBefore(items[(int)mid], target, descending))
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return FromIndex(lo, items.Count, pageSize);
    }

    /// <summary>
    /// The page that holds the item at <paramref name="index"/> (the number of items before the target); past the end
    /// of the list that is the last item.
    /// </summary>
    public static JumpResult FromIndex(long index, long total, int pageSize)
    {
        if (pageSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        }

        if (total <= 0)
        {
            return new JumpResult(1, 0, 0);
        }

        index = Math.Clamp(index, 0, total - 1);
        var skip = (int)(index - index % pageSize);
        return new JumpResult((int)(index / pageSize) + 1, skip, total);
    }

    /// <summary>True when the first dated item is newer than the last, false when older, null when that says nothing.</summary>
    private static bool? DatesDescending(IReadOnlyList<ListProbeItem> items)
    {
        var first = items.FirstOrDefault(i => i.Date is not null)?.Date;
        var last = items.LastOrDefault(i => i.Date is not null)?.Date;
        return first is null || last is null || first == last ? null : first > last;
    }

    private static bool Belongs(ListProbeItem item, JumpTarget target) => target switch
    {
        LetterTarget letter => NameBucket.Of(item.Name) == char.ToUpperInvariant(letter.Letter),
        MonthTarget month => item.Date is { } date && date.Year == month.Year && date.Month == month.Month,
        _ => throw new ArgumentException("Unknown jump target.", nameof(target)),
    };

    private static bool IsBefore(ListProbeItem item, JumpTarget target, bool descending)
    {
        switch (target)
        {
            case LetterTarget letter:
                var rank = NameBucket.Rank(NameBucket.Of(item.Name));
                var targetRank = NameBucket.Rank(char.ToUpperInvariant(letter.Letter));
                return descending ? rank > targetRank : rank < targetRank;

            case MonthTarget month:
                if (item.Date is not { } date)
                {
                    return !descending;
                }

                var start = new DateTime(month.Year, month.Month, 1);
                return descending ? date >= start.AddMonths(1) : date < start;

            default:
                throw new ArgumentException("Unknown jump target.", nameof(target));
        }
    }
}
