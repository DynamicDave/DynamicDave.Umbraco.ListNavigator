using DynamicDave.Umbraco.ListNavigator.Jump;
using DynamicDave.Umbraco.ListNavigator.Models;

namespace DynamicDave.Umbraco.ListNavigator.Tests;

public class ApiModelsTests
{
    [Fact]
    public void Settings_maps_every_flag()
    {
        var s = SettingsResponse.From(new ListNavigatorOptions
        {
            Content = false, Media = true, Members = false, Users = true, Other = false,
        });

        Assert.False(s.Content);
        Assert.True(s.Media);
        Assert.False(s.Members);
        Assert.True(s.Users);
        Assert.False(s.Other);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1001)]
    public void Parse_rejects_page_size_outside_range(int pageSize)
    {
        Assert.Null(JumpRequest.Parse(pageSize, "A", null, null, out var error));
        Assert.Equal("invalid-page-size", error);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    public void Parse_accepts_page_size_limits(int pageSize)
        => Assert.IsType<LetterTarget>(JumpRequest.Parse(pageSize, "A", null, null, out _));

    [Theory]
    [InlineData(null, null, null)]   // neither
    [InlineData("A", 2024, 5)]       // both
    [InlineData("AB", null, null)]   // too long
    [InlineData("1", null, null)]    // not a letter
    [InlineData("é", null, null)]
    [InlineData(null, 2024, null)]   // half a month target
    [InlineData(null, null, 5)]
    [InlineData(null, 2024, 0)]
    [InlineData(null, 2024, 13)]
    [InlineData(null, 0, 5)]
    [InlineData(null, -1, 5)]
    [InlineData(null, 9999, 12)]     // would overflow DateTime.AddMonths in the search
    [InlineData(null, 10000, 1)]
    public void Parse_rejects_invalid_targets(string? letter, int? year, int? month)
    {
        Assert.Null(JumpRequest.Parse(50, letter, year, month, out var error));
        Assert.Equal("invalid-target", error);
    }

    [Theory]
    [InlineData("a", 'A')]
    [InlineData("M", 'M')]
    [InlineData("#", '#')]
    public void Parse_accepts_letters(string letter, char expected)
        => Assert.Equal(new LetterTarget(expected), JumpRequest.Parse(50, letter, null, null, out _));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(9998, 12)]
    [InlineData(2024, 6)]
    public void Parse_accepts_months(int year, int month)
        => Assert.Equal(new MonthTarget(year, month), JumpRequest.Parse(50, null, year, month, out _));

    [Fact]
    public async Task Extreme_month_targets_do_not_throw_in_the_search()
    {
        var probe = FakesFor.Dates();
        foreach (var descending in new[] { false, true })
        {
            foreach (var (y, m) in new[] { (1, 1), (9998, 12) })
            {
                var target = JumpRequest.Parse(50, null, y, m, out _)!;
                await JumpSearch.FindAsync(probe, target, descending, 50, CancellationToken.None);
            }
        }
    }

    private static class FakesFor
    {
        public static Fakes.FakeListProbe Dates() => Fakes.FakeListProbe.FromDates((new DateTime(2024, 1, 1), 10));
    }
}
