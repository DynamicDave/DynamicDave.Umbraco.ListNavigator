using System.Diagnostics;
using DynamicDave.Umbraco.ListNavigator.Jump;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Xunit.Abstractions;
using UmbConstants = Umbraco.Cms.Core.Constants;

namespace DynamicDave.Umbraco.ListNavigator.IntegrationTests;

/// <summary>
/// Times jumps in a large media list, with and without a filter that matches every item, and a read of the filtered
/// list through the search service that loads every entity. Runs only when
/// <c>LISTNAVIGATOR_PERF_ITEMS</c> holds the number of items to create (e.g. 100000); best on SQL Server
/// (<c>LISTNAVIGATOR_TEST_SQLSERVER</c>). Run it on its own: <c>dotnet test --filter FilteredJumpPerformanceTests</c>.
/// </summary>
[Collection(ListSiteCollection.Name)]
public sealed class FilteredJumpPerformanceTests(ListSiteFixture site, ITestOutputHelper output)
{
    private const string Filter = "widget";

    private static readonly string[] Adjectives =
    [
        "Amber", "Bright", "Crisp", "Dusty", "Eager", "Frosty", "Golden", "Hollow", "Ivory", "Jolly", "Keen", "Lucky", "Misty",
        "Noble", "Opal", "Plain", "Quiet", "Rustic", "Silver", "Tidy", "Urban", "Velvet", "Wild", "Xenial", "Young", "Zesty",
    ];

    [PerformanceFact]
    public async Task Jumps_in_a_large_list()
    {
        var count = int.Parse(Environment.GetEnvironmentVariable(PerformanceFactAttribute.Variable)!);
        var folder = await SeedAsync(count);
        var resolver = site.Services.GetRequiredService<JumpListResolver>();
        var query = site.Services.GetRequiredService<JumpListQuery>();

        async Task Time(string label, string orderBy, Direction direction, string? filter, Func<JumpList, Task<object>> run)
        {
            var times = new List<long>();
            object? result = null;
            for (var i = 0; i < 3; i++)
            {
                var watch = Stopwatch.StartNew();
                var list = (await resolver.ResolveMediaAsync(folder.Key, null, orderBy, direction, filter)).List!;
                result = await run(list);
                times.Add(watch.ElapsedMilliseconds);
            }

            output.WriteLine($"{label}: {string.Join(" / ", times)} ms -> {result}");
        }

        await Time("unfiltered letter M", "name", Direction.Ascending, null, async l => await ListJump.FindAsync(query, l, new LetterTarget('M'), 50, CancellationToken.None));
        await Time("unfiltered month 2016-06 desc", "createDate", Direction.Descending, null, async l => await ListJump.FindAsync(query, l, new MonthTarget(2016, 6), 50, CancellationToken.None));
        await Time("filtered letter M", "name", Direction.Ascending, Filter, async l => await ListJump.FindAsync(query, l, new LetterTarget('M'), 50, CancellationToken.None));
        await Time("filtered month 2016-06 desc", "createDate", Direction.Descending, Filter, async l => await ListJump.FindAsync(query, l, new MonthTarget(2016, 6), 50, CancellationToken.None));
        await Time("filtered bounds", "createDate", Direction.Descending, Filter, async l => await ListJump.BoundsAsync(query, l, CancellationToken.None));
        // What a read through the search service costs when it loads every match (the way the 19.0 code read it)
        var search = site.Services.GetRequiredService<IMediaSearchService>();
        var total = (await search.SearchChildrenAsync(Filter, folder.Key, [], Ordering.By("name"), false, 0, 1)).Total;
        var at9990 = (await search.SearchChildrenAsync(Filter, folder.Key, [], Ordering.By("name"), false, 9_990, 50)).Items.Count();
        var at10000 = (await search.SearchChildrenAsync(Filter, folder.Key, [], Ordering.By("name"), false, 10_000, 50)).Items.Count();
        output.WriteLine($"search service: total {total}, items at skip 9990: {at9990}, at skip 10000: {at10000}");
        for (var i = 0; i < 2; i++)
        {
            var watch = Stopwatch.StartNew();
            var read = 0L;
            while (true)
            {
                var page = await search.SearchChildrenAsync(Filter, folder.Key, [], Ordering.By("name"), false, (int)read, 500);
                read += page.Items.Count();
                if (read >= page.Total || !page.Items.Any())
                {
                    break;
                }
            }

            output.WriteLine($"service read of {read} entities: {watch.ElapsedMilliseconds} ms");
        }

        await Time("narrow filter letter Z", "name", Direction.Ascending, "zesty", async l => await ListJump.FindAsync(query, l, new LetterTarget('Z'), 50, CancellationToken.None));
    }

    private async Task<IMedia> SeedAsync(int count)
    {
        var media = site.Services.GetRequiredService<IMediaService>();
        var folder = media.CreateMedia("Performance folder", UmbConstants.System.Root, "lnMediaFolder");
        media.Save(folder);

        var watch = Stopwatch.StartNew();
        IMedia? last = null;
        for (var i = 0; i < count; i++)
        {
            last = media.CreateMedia($"{Adjectives[i % Adjectives.Length]} {Filter} {i:000000}", folder, UmbConstants.Conventions.MediaTypes.Folder);
            last.CreateDate = new DateTime(2015, 1, 1).AddMinutes(i * 90.0);
            media.Save(last);
            if (i % 10_000 == 9_999)
            {
                output.WriteLine($"  {i + 1} saved after {watch.Elapsed.TotalSeconds:0} s");
            }
        }

        output.WriteLine($"seeded {count} in {watch.Elapsed.TotalSeconds:0} s");

        var search = site.Services.GetRequiredService<IMediaSearchService>();
        var deadline = DateTime.UtcNow.AddMinutes(60);
        watch.Restart();
        while ((await search.SearchChildrenAsync(Filter, folder.Key, [], Ordering.By("name"), false, 0, 1)).Total < count)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The search index did not catch up");
            }

            await Task.Delay(1000);
        }

        output.WriteLine($"indexed in {watch.Elapsed.TotalSeconds:0} s more");
        return folder;
    }
}

/// <summary>A fact that runs only when <c>LISTNAVIGATOR_PERF_ITEMS</c> is set.</summary>
public sealed class PerformanceFactAttribute : FactAttribute
{
    public const string Variable = "LISTNAVIGATOR_PERF_ITEMS";

    public PerformanceFactAttribute()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable(Variable), out var count) || count <= 0)
        {
            Skip = $"Set {Variable} to the number of items to time jumps on.";
        }
    }
}
