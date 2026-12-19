using DynamicDave.Umbraco.ListNavigator.Jump;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;

namespace DynamicDave.Umbraco.ListNavigator.IntegrationTests;

/// <summary>
/// The jump reads the list with its own lean query. These tests hold it to Umbraco's list view services: the same
/// items in the same order, for every jump sort field, both directions, with and without a culture and a filter.
/// </summary>
[Collection(ListSiteCollection.Name)]
public sealed class JumpListOrderTests(ListSiteFixture site)
{
    public static readonly TheoryData<string, string, Direction, string?, string?> DocumentCases = BuildDocumentCases();

    private UmbracoListReader Umbraco => new(
        site.Services.GetRequiredService<IContentListViewService>(),
        site.Services.GetRequiredService<IMediaListViewService>(),
        site.Admin);

    private JumpListResolver Resolver => site.Services.GetRequiredService<JumpListResolver>();

    private JumpListQuery Query => site.Services.GetRequiredService<JumpListQuery>();

    private Guid Folder(string name) => name switch
    {
        "invariant" => site.InvariantFolder.Key,
        "variant" => site.VariantFolder.Key,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory]
    [MemberData(nameof(DocumentCases))]
    public async Task Document_order_equals_Umbraco_list(string folder, string orderBy, Direction direction, string? culture, string? filter)
    {
        var expected = await Umbraco.ReadDocumentsAsync(Folder(folder), null, orderBy, culture, direction, filter);
        Assert.Null(expected.Status);

        var resolved = await Resolver.ResolveDocumentAsync(Folder(folder), null, orderBy, culture, direction, filter);
        Assert.Null(resolved.Error);
        var rows = await Query.ReadAsync(resolved.List!, CancellationToken.None);

        if (folder == "invariant" && filter is not null && MatchingFilters.Contains(filter))
        {
            Assert.NotEmpty(expected.Items);
        }

        Assert.Equal(expected.Items.Select(i => i.Id).ToList(), rows.Select(r => r.Id).ToList());
    }

    /// <summary>Filters that the search index matches in the invariant folder (a word prefix, a word, an accented prefix).</summary>
    private static readonly string[] MatchingFilters = ["a", "kiwi", "É"];

    [Fact]
    public async Task Document_filter_on_a_key_finds_that_item()
    {
        var child = (await Umbraco.ReadDocumentsAsync(site.InvariantFolder.Key, null, "name", null, Direction.Ascending, null)).Items[5];
        var filter = child.Key.ToString();

        var expected = await Umbraco.ReadDocumentsAsync(site.InvariantFolder.Key, null, "name", null, Direction.Ascending, filter);
        var resolved = await Resolver.ResolveDocumentAsync(site.InvariantFolder.Key, null, "name", null, Direction.Ascending, filter);
        var rows = await Query.ReadAsync(resolved.List!, CancellationToken.None);

        Assert.Equal([child.Id], expected.Items.Select(i => i.Id).ToArray());
        Assert.Equal([child.Id], rows.Select(r => r.Id).ToArray());
    }

    [Theory]
    [InlineData("name", Direction.Ascending, null)]
    [InlineData("name", Direction.Descending, null)]
    [InlineData("name", Direction.Ascending, "a")]
    [InlineData("name", Direction.Descending, "edition")]
    [InlineData("createDate", Direction.Ascending, null)]
    [InlineData("createDate", Direction.Descending, null)]
    [InlineData("updateDate", Direction.Ascending, null)]
    [InlineData("updateDate", Direction.Descending, "e")]
    public async Task Media_order_equals_Umbraco_list(string orderBy, Direction direction, string? filter)
    {
        var expected = await Umbraco.ReadMediaAsync(site.MediaFolder.Key, null, orderBy, direction, filter);
        Assert.Null(expected.Status);

        var resolved = await Resolver.ResolveMediaAsync(site.MediaFolder.Key, null, orderBy, direction, filter);
        Assert.Null(resolved.Error);
        var rows = await Query.ReadAsync(resolved.List!, CancellationToken.None);

        if (filter is not null)
        {
            Assert.NotEmpty(expected.Items);
        }

        Assert.Equal(expected.Items.Select(i => i.Id).ToList(), rows.Select(r => r.Id).ToList());
    }

    [Fact]
    public async Task Media_root_order_equals_Umbraco_list()
    {
        var expected = await Umbraco.ReadMediaAsync(null, null, "updateDate", Direction.Descending, null);
        Assert.Null(expected.Status);

        var resolved = await Resolver.ResolveMediaAsync(null, null, "updateDate", Direction.Descending, null);
        Assert.Null(resolved.Error);
        var rows = await Query.ReadAsync(resolved.List!, CancellationToken.None);

        Assert.NotEmpty(rows);
        Assert.Equal(expected.Items.Select(i => i.Id).ToList(), rows.Select(r => r.Id).ToList());
    }

    private static TheoryData<string, string, Direction, string?, string?> BuildDocumentCases()
    {
        var data = new TheoryData<string, string, Direction, string?, string?>();
        foreach (var folder in new[] { "invariant", "variant" })
        {
            foreach (var orderBy in new[] { "name", "createDate", "updateDate" })
            {
                foreach (var direction in new[] { Direction.Ascending, Direction.Descending })
                {
                    foreach (var culture in new string?[] { null, "en-US", "nl-NL" })
                    {
                        data.Add(folder, orderBy, direction, culture, null);
                    }
                }
            }

            // The editor's search text as Umbraco 19's search index reads it: a word prefix, a word, an accented prefix,
            // two words, and one that matches nothing
            foreach (var filter in new[] { "a", "kiwi", "É", "apple pie", "zz-no-match" })
            {
                data.Add(folder, "name", Direction.Ascending, "nl-NL", filter);
                data.Add(folder, "name", Direction.Descending, null, filter);
            }
        }

        return data;
    }
}
