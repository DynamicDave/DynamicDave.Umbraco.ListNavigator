using DynamicDave.Umbraco.ListNavigator.Jump;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;

namespace DynamicDave.Umbraco.ListNavigator.IntegrationTests;

/// <summary>
/// A jump through the lean query lands on the same page as the binary search over Umbraco's own list, and a request
/// that Umbraco's list service refuses is refused with the same status.
/// </summary>
[Collection(ListSiteCollection.Name)]
public sealed class JumpListResultTests(ListSiteFixture site)
{
    private const int PageSize = 7;

    private UmbracoListReader Umbraco => new(
        site.Services.GetRequiredService<IContentListViewService>(),
        site.Services.GetRequiredService<IMediaListViewService>(),
        site.Admin);

    private JumpListResolver Resolver => site.Services.GetRequiredService<JumpListResolver>();

    private JumpListQuery Query => site.Services.GetRequiredService<JumpListQuery>();

    public static TheoryData<bool, Direction, string?> LetterCases => new()
    {
        { false, Direction.Ascending, null },
        { false, Direction.Descending, null },
        { true, Direction.Ascending, "nl-NL" },
        { true, Direction.Descending, "nl-NL" },
        { true, Direction.Ascending, "en-US" },
    };

    [Theory]
    [MemberData(nameof(LetterCases))]
    public async Task Letter_jumps_match_the_search_over_Umbraco_list(bool variant, Direction direction, string? culture)
    {
        var parent = variant ? site.VariantFolder.Key : site.InvariantFolder.Key;
        var items = (await Umbraco.ReadDocumentsAsync(parent, null, "name", culture, direction, null)).Items;
        var reference = UmbracoListReader.Probe(items, "name", culture);
        var list = (await Resolver.ResolveDocumentAsync(parent, null, "name", culture, direction, null)).List!;

        foreach (var letter in "#ABCDEIKMOSUXZ")
        {
            var target = new LetterTarget(letter);
            var expected = await JumpSearch.FindAsync(reference, target, direction == Direction.Descending, PageSize, CancellationToken.None);
            var actual = await ListJump.FindAsync(Query, list, target, PageSize, CancellationToken.None);
            Assert.Equal(expected, actual);
        }
    }

    [Theory]
    [InlineData("createDate", Direction.Ascending)]
    [InlineData("createDate", Direction.Descending)]
    [InlineData("updateDate", Direction.Ascending)]
    [InlineData("updateDate", Direction.Descending)]
    public async Task Month_jumps_match_the_search_over_Umbraco_list(string orderBy, Direction direction)
    {
        var parent = site.InvariantFolder.Key;
        var items = (await Umbraco.ReadDocumentsAsync(parent, null, orderBy, null, direction, null)).Items;
        var reference = UmbracoListReader.Probe(items, orderBy, null);
        var list = (await Resolver.ResolveDocumentAsync(parent, null, orderBy, null, direction, null)).List!;

        var now = DateTime.Now;
        var months = new List<(int Year, int Month)> { (2000, 1), (2021, 3), (2021, 4), (2021, 5), (now.Year, now.Month), (9998, 12) };
        foreach (var (year, month) in months)
        {
            var target = new MonthTarget(year, month);
            var expected = await JumpSearch.FindAsync(reference, target, direction == Direction.Descending, PageSize, CancellationToken.None);
            var actual = await ListJump.FindAsync(Query, list, target, PageSize, CancellationToken.None);
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public async Task Media_jumps_match_the_search_over_Umbraco_list()
    {
        foreach (var direction in new[] { Direction.Ascending, Direction.Descending })
        {
            var items = (await Umbraco.ReadMediaAsync(site.MediaFolder.Key, null, "name", direction, null)).Items;
            var reference = UmbracoListReader.Probe(items, "name", null);
            var list = (await Resolver.ResolveMediaAsync(site.MediaFolder.Key, null, "name", direction, null)).List!;
            foreach (var letter in "#AEMZ")
            {
                var expected = await JumpSearch.FindAsync(reference, new LetterTarget(letter), direction == Direction.Descending, PageSize, CancellationToken.None);
                Assert.Equal(expected, await ListJump.FindAsync(Query, list, new LetterTarget(letter), PageSize, CancellationToken.None));
            }

            var byDate = (await Umbraco.ReadMediaAsync(site.MediaFolder.Key, null, "createDate", direction, null)).Items;
            var dateList = (await Resolver.ResolveMediaAsync(site.MediaFolder.Key, null, "createDate", direction, null)).List!;
            var month = new MonthTarget(2021, 3);
            var expectedMonth = await JumpSearch.FindAsync(UmbracoListReader.Probe(byDate, "createDate", null), month, direction == Direction.Descending, PageSize, CancellationToken.None);
            Assert.Equal(expectedMonth, await ListJump.FindAsync(Query, dateList, month, PageSize, CancellationToken.None));
        }
    }

    [Theory]
    [InlineData("createDate", Direction.Ascending)]
    [InlineData("updateDate", Direction.Descending)]
    [InlineData("name", Direction.Ascending)]
    public async Task Bounds_are_the_dates_of_the_first_and_last_item(string orderBy, Direction direction)
    {
        var items = (await Umbraco.ReadDocumentsAsync(site.InvariantFolder.Key, null, orderBy, null, direction, null)).Items;
        var list = (await Resolver.ResolveDocumentAsync(site.InvariantFolder.Key, null, orderBy, null, direction, null)).List!;

        var (first, last) = await ListJump.BoundsAsync(Query, list, CancellationToken.None);

        var probe = UmbracoListReader.Probe(items, orderBy, null);
        var expectedFirst = (await probe.ReadAsync(0, CancellationToken.None)).Item!.Date;
        var expectedLast = (await probe.ReadAsync(items.Count - 1, CancellationToken.None)).Item!.Date;
        Assert.Equal(expectedFirst, first);
        Assert.Equal(expectedLast, last);

        // The kind decides how the date is written in the JSON response ("Z" or not): the same as Umbraco's own dates
        Assert.Equal(expectedFirst?.Kind, first?.Kind);
        Assert.Equal(expectedLast?.Kind, last?.Kind);
    }

    [Fact]
    public async Task Empty_list_jumps_to_page_one()
    {
        var list = (await Resolver.ResolveDocumentAsync(site.InvariantFolder.Key, null, "name", null, Direction.Ascending, "zz-no-match")).List!;
        Assert.Equal(new JumpResult(1, 0, 0), await ListJump.FindAsync(Query, list, new LetterTarget('M'), PageSize, CancellationToken.None));
        Assert.Equal(new JumpResult(1, 0, 0), await ListJump.FindAsync(Query, list with { Field = JumpField.CreateDate }, new MonthTarget(2021, 3), PageSize, CancellationToken.None));
    }

    public static TheoryData<string, string, string?> RefusedDocumentCases => new()
    {
        { "folder", "published", null },          // not a column of the list view
        { "folder", "sortorder", null },          // aliases are matched case-sensitively
        { "folder", "name", "random" },           // unknown data type
        { "folder", "name", "listview" },         // a data type that is not a property of the type
        { "plain", "name", null },                // not a collection
        { "missing", "name", null },              // no such document
    };

    [Theory]
    [MemberData(nameof(RefusedDocumentCases))]
    public async Task Refused_document_requests_get_Umbraco_status(string parent, string orderBy, string? dataType)
    {
        var parentKey = parent switch
        {
            "folder" => site.InvariantFolder.Key,
            "plain" => site.PlainDocument.Key,
            _ => Guid.NewGuid(),
        };
        Guid? dataTypeKey = dataType switch
        {
            "random" => Guid.NewGuid(),
            "listview" => site.ListViewDataTypeKey,
            _ => null,
        };

        var expected = await Umbraco.ReadDocumentsAsync(parentKey, dataTypeKey, orderBy, null, Direction.Ascending, null);
        var resolved = await Resolver.ResolveDocumentAsync(parentKey, dataTypeKey, orderBy, null, Direction.Ascending, null);

        Assert.NotNull(expected.Status);
        Assert.Equal(expected.Status, resolved.Error);
    }

    [Theory]
    [InlineData("NAME")]
    [InlineData("sortOrder")]
    public async Task Accepted_orders_that_are_not_jump_fields_resolve_without_a_field(string orderBy)
    {
        var expected = await Umbraco.ReadDocumentsAsync(site.InvariantFolder.Key, null, orderBy, null, Direction.Ascending, null);
        var resolved = await Resolver.ResolveDocumentAsync(site.InvariantFolder.Key, null, orderBy, null, Direction.Ascending, null);

        Assert.Null(expected.Status);
        Assert.Null(resolved.Error);
        Assert.Equal(orderBy == "NAME" ? JumpField.Name : null, resolved.List!.Field);
    }

    [Theory]
    [InlineData("published", null)]
    [InlineData("name", "random")]
    public async Task Refused_media_requests_get_Umbraco_status(string orderBy, string? dataType)
    {
        Guid? dataTypeKey = dataType is null ? null : Guid.NewGuid();
        foreach (var parent in new Guid?[] { site.MediaFolder.Key, null, Guid.NewGuid() })
        {
            var expected = await Umbraco.ReadMediaAsync(parent, dataTypeKey, orderBy, Direction.Ascending, null);
            var resolved = await Resolver.ResolveMediaAsync(parent, dataTypeKey, orderBy, Direction.Ascending, null);
            Assert.Equal(expected.Status, resolved.Error);
        }
    }
}
