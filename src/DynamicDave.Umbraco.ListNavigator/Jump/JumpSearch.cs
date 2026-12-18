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

        var index = lo >= total ? total - 1 : lo;
        var skip = (int)(index - index % pageSize);
        return new JumpResult((int)(index / pageSize) + 1, skip, total);
    }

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
