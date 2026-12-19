using Umbraco.Cms.Core;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>Runs a jump in a list read by <see cref="JumpListQuery"/>.</summary>
public static class ListJump
{
    /// <summary>
    /// The page of the target. A letter is looked up in memory over the list's names
    /// (<see cref="JumpSearch.FindInList"/>: the first name in the letter's bucket); a month counts the items before it
    /// in one query. A filtered list comes from the search index, in the index's order, so a month is looked up in its
    /// rows like a letter: the first row of the month in the order the rows came in.
    /// </summary>
    public static async Task<JumpResult> FindAsync(JumpListQuery query, JumpList list, JumpTarget target, int pageSize, CancellationToken ct)
    {
        switch (target)
        {
            case LetterTarget when list.Field == JumpField.Name:
            case MonthTarget when list.Field is (JumpField.CreateDate or JumpField.UpdateDate) && JumpListQuery.IsFiltered(list):
                var rows = await query.ReadAsync(list, ct);
                return JumpSearch.FindInList(Items(rows), target, list.Direction == Direction.Descending, pageSize);

            case MonthTarget month when list.Field is JumpField.CreateDate or JumpField.UpdateDate:
                var (total, before) = await query.CountMonthAsync(list, month, ct);
                return JumpSearch.FromIndex(before, total, pageSize);

            default:
                throw new ArgumentException("The target does not fit the list's sort field.", nameof(target));
        }
    }

    /// <summary>
    /// The oldest and newest date of the list, in the list's direction (the dates of its first and last item when it is
    /// sorted on that date); nulls for an empty list or one not sorted on a date.
    /// </summary>
    public static async Task<(DateTime? First, DateTime? Last)> BoundsAsync(JumpListQuery query, JumpList list, CancellationToken ct)
    {
        if (list.Field is not (JumpField.CreateDate or JumpField.UpdateDate))
        {
            return (null, null);
        }

        if (JumpListQuery.IsFiltered(list))
        {
            // The index need not sort a filtered list on the date, so its first and last rows are not the ends of the
            // range: take the oldest and newest date, in the list's direction.
            var dates = (await query.ReadAsync(list, ct)).Select(r => r.Date).OfType<DateTime>().ToList();
            if (dates.Count == 0)
            {
                return (null, null);
            }

            var (oldest, newest) = (dates.Min(), dates.Max());
            return list.Direction == Direction.Descending ? (newest, oldest) : (oldest, newest);
        }

        var (min, max) = await query.DateRangeAsync(list, ct);
        return list.Direction == Direction.Descending ? (max, min) : (min, max);
    }

    /// <summary>Whether a target can be jumped to in a list with this sort field.</summary>
    public static bool Fits(JumpTarget target, JumpField field) => target switch
    {
        LetterTarget => field == JumpField.Name,
        MonthTarget => field is JumpField.CreateDate or JumpField.UpdateDate,
        _ => false,
    };

    private static List<ListProbeItem> Items(IReadOnlyList<JumpListRow> rows)
        => rows.Select(r => new ListProbeItem(r.Name, r.Date)).ToList();
}
