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
}
