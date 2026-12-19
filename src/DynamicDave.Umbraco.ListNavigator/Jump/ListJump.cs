using Umbraco.Cms.Core;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>Runs a jump in a list read by <see cref="JumpListQuery"/>.</summary>
public static class ListJump
{
    /// <summary>
    /// The page of the first item that is not before the target. A letter runs <see cref="JumpSearch"/> in memory over
    /// the list's names; a month counts the items before it in one query. A filtered list comes from the search index,
    /// in the index's order, so a month is searched in its rows like a letter.
    /// </summary>
    public static async Task<JumpResult> FindAsync(JumpListQuery query, JumpList list, JumpTarget target, int pageSize, CancellationToken ct)
    {
        switch (target)
        {
            case LetterTarget when list.Field == JumpField.Name:
            case MonthTarget when list.Field is (JumpField.CreateDate or JumpField.UpdateDate) && JumpListQuery.IsFiltered(list):
                var rows = await query.ReadAsync(list, ct);
                return await JumpSearch.FindAsync(new RowsProbe(rows), target, list.Direction == Direction.Descending, pageSize, ct);

            case MonthTarget month when list.Field is JumpField.CreateDate or JumpField.UpdateDate:
                var (total, before) = await query.CountMonthAsync(list, month, ct);
                return JumpSearch.FromIndex(before, total, pageSize);

            default:
                throw new ArgumentException("The target does not fit the list's sort field.", nameof(target));
        }
    }

    /// <summary>The dates of the first and last item in list order; nulls for an empty list or one not sorted on a date.</summary>
    public static async Task<(DateTime? First, DateTime? Last)> BoundsAsync(JumpListQuery query, JumpList list, CancellationToken ct)
    {
        if (list.Field is not (JumpField.CreateDate or JumpField.UpdateDate))
        {
            return (null, null);
        }

        if (JumpListQuery.IsFiltered(list))
        {
            var rows = await query.ReadAsync(list, ct);
            return rows.Count == 0 ? (null, null) : (rows[0].Date, rows[^1].Date);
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

    private sealed class RowsProbe(IReadOnlyList<JumpListRow> rows) : IListProbe
    {
        public Task<ProbePage> ReadAsync(int skip, CancellationToken ct)
            => Task.FromResult(new ProbePage(
                rows.Count,
                skip >= 0 && skip < rows.Count ? new ListProbeItem(rows[skip].Name, rows[skip].Date) : null));
    }
}
