using DynamicDave.Umbraco.ListNavigator.Jump;
using DynamicDave.Umbraco.ListNavigator.Tests.Fakes;

namespace DynamicDave.Umbraco.ListNavigator.Tests;

public class JumpSearchTests
{
    private static FakeListProbe AbmList() => FakeListProbe.FromNames(("A", 120), ("B", 30), ("M", 50));

    private static Task<JumpResult> Find(FakeListProbe probe, JumpTarget target, bool descending, int pageSize)
        => JumpSearch.FindAsync(probe, target, descending, pageSize, CancellationToken.None);

    [Fact]
    public async Task Finds_first_item_of_letter_ascending()
    {
        var result = await Find(AbmList(), new LetterTarget('M'), false, 50);
        Assert.Equal(150, result.Skip);
        Assert.Equal(4, result.PageNumber);
        Assert.Equal(200, result.Total);
    }

    [Fact]
    public async Task Absent_letter_lands_on_next_letter()
    {
        var result = await Find(AbmList(), new LetterTarget('C'), false, 50);
        Assert.Equal(150, result.Skip);
        Assert.Equal(4, result.PageNumber);
    }

    [Fact]
    public async Task Letter_after_last_lands_on_last_page()
    {
        var result = await Find(AbmList(), new LetterTarget('Z'), false, 50);
        Assert.Equal(4, result.PageNumber);
    }

    [Fact]
    public async Task Descending_finds_first_item_of_letter_from_top()
    {
        var probe = FakeListProbe.FromNames(("Z", 10), ("M", 40), ("A", 60));
        var m = await Find(probe, new LetterTarget('M'), true, 25);
        Assert.Equal(1, m.PageNumber);
        var a = await Find(probe, new LetterTarget('A'), true, 25);
        Assert.Equal(3, a.PageNumber);
        Assert.Equal(50, a.Skip);
    }

    [Fact]
    public async Task Hash_lands_on_first_page_when_digits_sort_first()
    {
        var probe = FakeListProbe.FromNames(("1", 10), ("A", 100));
        var result = await Find(probe, new LetterTarget('#'), false, 25);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(0, result.Skip);
    }

    [Fact]
    public async Task Month_target_finds_first_item_in_month()
    {
        var probe = FakeListProbe.FromDates(
            (new DateTime(2024, 1, 5), 30), (new DateTime(2024, 2, 10), 30), (new DateTime(2024, 3, 15), 30));
        var result = await Find(probe, new MonthTarget(2024, 2), false, 25);
        Assert.Equal(2, result.PageNumber); // index 30 -> page 2
        Assert.Equal(25, result.Skip);
    }

    [Fact]
    public async Task Month_target_descending()
    {
        var probe = FakeListProbe.FromDates(
            (new DateTime(2024, 3, 15), 30), (new DateTime(2024, 2, 10), 30), (new DateTime(2024, 1, 5), 30));
        var feb = await Find(probe, new MonthTarget(2024, 2), true, 25);
        Assert.Equal(2, feb.PageNumber); // index 30
        var jan = await Find(probe, new MonthTarget(2024, 1), true, 25);
        Assert.Equal(3, jan.PageNumber); // index 60
        Assert.Equal(50, jan.Skip);
    }

    [Fact]
    public async Task Month_descending_handles_december_rollover()
    {
        var probe = FakeListProbe.FromDates((new DateTime(2025, 1, 2), 5), (new DateTime(2024, 12, 20), 5));
        var result = await Find(probe, new MonthTarget(2024, 12), true, 3);
        Assert.Equal(2, result.PageNumber); // index 5 -> page 2
    }

    [Fact]
    public async Task Empty_list_returns_page_one()
    {
        var result = await Find(new FakeListProbe([]), new LetterTarget('A'), false, 50);
        Assert.Equal(new JumpResult(1, 0, 0), result);
    }

    [Fact]
    public async Task Single_page_list_returns_page_one()
    {
        var probe = FakeListProbe.FromNames(("A", 5), ("M", 5));
        var result = await Find(probe, new LetterTarget('M'), false, 50);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(0, result.Skip);
    }

    [Fact]
    public async Task Null_dates_count_as_before_ascending_and_not_before_descending()
    {
        var items = new[] { new ListProbeItem(null, null), new ListProbeItem(null, new DateTime(2024, 5, 1)) };
        var asc = await Find(new FakeListProbe(items), new MonthTarget(2024, 5), false, 1);
        Assert.Equal(2, asc.PageNumber);
        var desc = await Find(new FakeListProbe(items), new MonthTarget(2024, 5), true, 1);
        Assert.Equal(1, desc.PageNumber);
    }

    [Fact]
    public async Task Uses_at_most_log2_total_plus_two_probes()
    {
        var probe = FakeListProbe.FromNames(("A", 40000), ("B", 30000), ("M", 30000));
        var result = await Find(probe, new LetterTarget('M'), false, 50);
        Assert.Equal(70000 / 50 + 1, result.PageNumber);
        Assert.True(probe.Reads <= 19, $"reads: {probe.Reads}");
    }

    private static List<ListProbeItem> Names(params string[] names) => names.Select(n => new ListProbeItem(n, null)).ToList();

    private static List<ListProbeItem> Names(params (string Name, int Count)[] groups)
        => groups.SelectMany(g => Enumerable.Range(0, g.Count).Select(i => new ListProbeItem(g.Name + i, null))).ToList();

    [Fact]
    public void In_list_letter_lands_on_first_name_of_the_bucket_when_a_danish_collation_puts_A_ring_after_Z()
    {
        // Danish_Norwegian: Æ, Ø, Å sort after Z. Å decomposes to A, so a binary search for B that probes an Å item
        // reads "A, before B" and runs off to the end of the list.
        var items = Names(("A", 10), ("B", 10), ("M", 10), ("Z", 10), ("Æble", 10), ("Øl", 10), ("Ålborg", 60));

        Assert.Equal(new JumpResult(2, 10, 120), JumpSearch.FindInList(items, new LetterTarget('B'), false, 10));
        Assert.Equal(new JumpResult(1, 0, 120), JumpSearch.FindInList(items, new LetterTarget('A'), false, 10));
        Assert.Equal(new JumpResult(3, 20, 120), JumpSearch.FindInList(items, new LetterTarget('M'), false, 10));
        Assert.Equal(new JumpResult(4, 30, 120), JumpSearch.FindInList(items, new LetterTarget('Z'), false, 10));
    }

    [Fact]
    public void In_list_letter_lands_on_first_name_of_the_bucket_when_lowercase_sorts_after_Z()
    {
        // SQLite orders the culture name with a binary collation: lowercase initials form a second run after Z
        var items = Names("Apple", "Banana", "Mango", "Zebra", "apple pie", "banana split", "mango lassi", "zebra crossing");

        Assert.Equal(new JumpResult(1, 0, 8), JumpSearch.FindInList(items, new LetterTarget('b'), false, 2));
        Assert.Equal(new JumpResult(2, 2, 8), JumpSearch.FindInList(items, new LetterTarget('M'), false, 2));
    }

    [Fact]
    public void In_list_letter_files_O_slash_and_ligatures_with_their_letter_in_a_latin1_order()
    {
        // Latin1_General: Ø with O, Æ with AE, ß with SS
        var items = Names("Aardvark", "Æble", "Apple", "Olive", "Ørsted", "Oslo", "Sand", "ß-test", "Sun");

        Assert.Equal(new JumpResult(1, 0, 9), JumpSearch.FindInList(items, new LetterTarget('A'), false, 3));
        Assert.Equal(new JumpResult(2, 3, 9), JumpSearch.FindInList(items, new LetterTarget('O'), false, 3));
        Assert.Equal(new JumpResult(3, 6, 9), JumpSearch.FindInList(items, new LetterTarget('S'), false, 3));
    }

    [Fact]
    public void In_list_letter_descending_takes_the_first_name_seen_from_the_top()
    {
        var items = Names(("Z", 10), ("M", 40), ("A", 60));
        Assert.Equal(new JumpResult(1, 0, 110), JumpSearch.FindInList(items, new LetterTarget('M'), true, 25));
        Assert.Equal(new JumpResult(3, 50, 110), JumpSearch.FindInList(items, new LetterTarget('A'), true, 25));
    }

    [Fact]
    public void In_list_absent_letter_falls_back_to_the_search()
    {
        var items = Names(("A", 120), ("B", 30), ("M", 50));
        Assert.Equal(new JumpResult(4, 150, 200), JumpSearch.FindInList(items, new LetterTarget('C'), false, 50));
        Assert.Equal(new JumpResult(4, 150, 200), JumpSearch.FindInList(items, new LetterTarget('Z'), false, 50));
        Assert.Equal(new JumpResult(1, 0, 0), JumpSearch.FindInList([], new LetterTarget('A'), false, 50));
    }

    private static List<ListProbeItem> Dates(params (int Year, int Month, int Count)[] groups)
        => groups.SelectMany(g => Enumerable.Range(0, g.Count).Select(i => new ListProbeItem(null, new DateTime(g.Year, g.Month, 1 + i)))).ToList();

    [Fact]
    public void In_list_month_takes_the_first_item_of_the_month_in_the_order_the_rows_came_in()
    {
        // Asked for descending, but the rows came back ascending (as the search index may return them)
        var items = Dates((2024, 1, 5), (2024, 2, 5), (2024, 4, 5), (2024, 5, 5));

        Assert.Equal(new JumpResult(2, 4, 20), JumpSearch.FindInList(items, new MonthTarget(2024, 2), true, 4)); // index 5
        Assert.Equal(new JumpResult(3, 8, 20), JumpSearch.FindInList(items, new MonthTarget(2024, 3), true, 4)); // absent: April, index 10
        Assert.Equal(new JumpResult(5, 16, 20), JumpSearch.FindInList(items, new MonthTarget(2030, 1), true, 4)); // after the last
    }

    [Fact]
    public void In_list_month_descending_rows_fall_back_in_their_own_direction()
    {
        var items = Dates((2024, 1, 5), (2024, 2, 5), (2024, 4, 5), (2024, 5, 5));
        items.Reverse(); // newest first

        Assert.Equal(new JumpResult(3, 8, 20), JumpSearch.FindInList(items, new MonthTarget(2024, 3), false, 4)); // absent: February, index 10
        Assert.Equal(new JumpResult(4, 12, 20), JumpSearch.FindInList(items, new MonthTarget(2024, 1), false, 4)); // index 15
    }

    [Fact]
    public void In_list_month_in_rows_not_sorted_on_the_date_goes_to_the_month_or_the_nearest_item()
    {
        // Umbraco 19's search index does not sort a filtered list on a date: the rows come in another order
        static ListProbeItem At(int year, int month, int day) => new(null, new DateTime(year, month, day));
        var items = new List<ListProbeItem> { At(2020, 1, 10), At(2021, 3, 5), At(2020, 6, 18), At(2020, 3, 30), At(2021, 1, 4), At(2020, 9, 6) };

        Assert.Equal(new JumpResult(3, 4, 6), JumpSearch.FindInList(items, new MonthTarget(2021, 1), true, 2)); // index 4
        Assert.Equal(new JumpResult(2, 2, 6), JumpSearch.FindInList(items, new MonthTarget(2020, 7), true, 2)); // nearest: 18 June, index 2
        Assert.Equal(new JumpResult(1, 0, 6), JumpSearch.FindInList(items, new MonthTarget(2010, 1), false, 2)); // nearest: the oldest, index 0
        Assert.Equal(new JumpResult(1, 0, 6), JumpSearch.FindInList(items, new MonthTarget(2030, 1), false, 2)); // nearest: the newest, index 1
    }

    [Theory]
    [InlineData(0, 200, 50, 1, 0)]
    [InlineData(49, 200, 50, 1, 0)]
    [InlineData(50, 200, 50, 2, 50)]
    [InlineData(150, 200, 50, 4, 150)]
    [InlineData(200, 200, 50, 4, 150)] // past the end: the last item
    [InlineData(999, 200, 7, 29, 196)]
    [InlineData(-3, 200, 50, 1, 0)]
    public void From_index_gives_the_page_that_holds_the_item(long index, long total, int pageSize, int page, int skip)
    {
        Assert.Equal(new JumpResult(page, skip, total), JumpSearch.FromIndex(index, total, pageSize));
    }

    [Fact]
    public void From_index_of_an_empty_list_is_page_one()
    {
        Assert.Equal(new JumpResult(1, 0, 0), JumpSearch.FromIndex(0, 0, 50));
    }

    [Fact]
    public async Task From_index_agrees_with_the_search_for_months()
    {
        // A month count ("items before the month") must land where the binary search over the same dates lands
        var dates = Enumerable.Range(0, 500).Select(i => new DateTime(2020, 1, 1).AddDays(i * 3)).ToArray();
        foreach (var descending in new[] { false, true })
        {
            var ordered = descending ? dates.Reverse().ToArray() : dates;
            foreach (var month in new[] { new MonthTarget(2019, 5), new MonthTarget(2020, 1), new MonthTarget(2021, 7), new MonthTarget(2024, 1) })
            {
                var start = new DateTime(month.Year, month.Month, 1);
                var before = descending ? ordered.Count(d => d >= start.AddMonths(1)) : ordered.Count(d => d < start);
                var expected = await Find(FakeListProbe.FromDates(ordered.Select(d => (d, 1)).ToArray()), month, descending, 25);
                Assert.Equal(expected, JumpSearch.FromIndex(before, ordered.Length, 25));
            }
        }
    }

    [Theory]
    [InlineData('M', JumpField.Name, true)]
    [InlineData('M', JumpField.CreateDate, false)]
    [InlineData(null, JumpField.UpdateDate, true)]
    [InlineData(null, JumpField.CreateDate, true)]
    [InlineData(null, JumpField.Name, false)]
    public void Letters_fit_names_and_months_fit_dates(char? letter, JumpField field, bool fits)
    {
        JumpTarget target = letter is { } c ? new LetterTarget(c) : new MonthTarget(2024, 5);
        Assert.Equal(fits, ListJump.Fits(target, field));
    }
}
