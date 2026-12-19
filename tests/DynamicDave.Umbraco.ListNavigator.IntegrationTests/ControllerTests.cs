using System.Security.Claims;
using Xunit.Abstractions;
using System.Text.Json;
using DynamicDave.Umbraco.ListNavigator.Controllers;
using DynamicDave.Umbraco.ListNavigator.Jump;
using DynamicDave.Umbraco.ListNavigator.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;

namespace DynamicDave.Umbraco.ListNavigator.IntegrationTests;

/// <summary>
/// The controller as the site builds it (real resolver and query), with the authorization outcome chosen by the test:
/// the order of checks (target, then browse permission, then the list) and the status codes of the API.
/// </summary>
[Collection(ListSiteCollection.Name)]
public sealed class ControllerTests(ListSiteFixture site, ITestOutputHelper output)
{
    private const int PageSize = 7;

    [Fact]
    public async Task Jump_returns_the_page_of_the_letter()
    {
        var items = (await Reader().ReadDocumentsAsync(site.InvariantFolder.Key, null, "name", null, Direction.Ascending, null)).Items;
        var expected = JumpSearch.FindInList(UmbracoListReader.Items(items, "name", null), new LetterTarget('M'), false, PageSize);

        var result = await Controller(allow: true).JumpDocument(CancellationToken.None, site.InvariantFolder.Key, "name", pageSize: PageSize, letter: "m");

        var body = Assert.IsType<JumpResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal((expected.PageNumber, expected.Skip, expected.Total), (body.PageNumber, body.Skip, body.Total));
    }

    [Fact]
    public async Task Media_jump_and_bounds_answer()
    {
        var controller = Controller(allow: true);

        var jump = await controller.JumpMedia(CancellationToken.None, site.MediaFolder.Key, "createDate", Direction.Descending, pageSize: PageSize, year: 2021, month: 3);
        var bounds = await controller.BoundsMedia(CancellationToken.None, site.MediaFolder.Key, "createDate");

        Assert.Equal(30, Assert.IsType<JumpResponse>(Assert.IsType<OkObjectResult>(jump).Value).Total);
        var range = Assert.IsType<BoundsResponse>(Assert.IsType<OkObjectResult>(bounds).Value);
        Assert.True(range.First < range.Last);
    }

    // Umbraco 19 filters a list view through the search index (words and word prefixes, not a substring), so the
    // filtered list differs from a SQL LIKE: "a" finds "aardvark" and "éclair au chocolat" but not "Banana".
    [Theory]
    [InlineData("a", 'E')]
    [InlineData("a", 'B')]
    [InlineData("kiwi", 'K')]
    public async Task Jump_in_a_filtered_list_counts_within_that_list(string filter, char letter)
    {
        var items = (await Reader().ReadDocumentsAsync(site.InvariantFolder.Key, null, "name", null, Direction.Ascending, filter)).Items;
        var expected = JumpSearch.FindInList(UmbracoListReader.Items(items, "name", null), new LetterTarget(letter), false, 1);

        var result = await Controller(allow: true).JumpDocument(
            CancellationToken.None, site.InvariantFolder.Key, "name", filter: filter, pageSize: 1, letter: letter.ToString());

        var body = Assert.IsType<JumpResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.NotEmpty(items);
        Assert.Equal(items.Count, body.Total);
        Assert.Equal((expected.PageNumber, expected.Skip, expected.Total), (body.PageNumber, body.Skip, body.Total));
    }

    [Fact]
    public async Task Media_month_jump_and_bounds_in_a_filtered_list()
    {
        const string filter = "edition";
        var items = (await Reader().ReadMediaAsync(site.MediaFolder.Key, null, "createDate", Direction.Descending, filter)).Items;
        var expected = JumpSearch.FindInList(UmbracoListReader.Items(items, "createDate", null), new MonthTarget(2021, 3), true, 1);
        var controller = Controller(allow: true);

        var jump = await controller.JumpMedia(CancellationToken.None, site.MediaFolder.Key, "createDate", Direction.Descending, filter, pageSize: 1, year: 2021, month: 3);
        var bounds = await controller.BoundsMedia(CancellationToken.None, site.MediaFolder.Key, "createDate", Direction.Descending, filter);

        var body = Assert.IsType<JumpResponse>(Assert.IsType<OkObjectResult>(jump).Value);
        Assert.Equal(2, items.Count);
        Assert.Equal((expected.PageNumber, expected.Skip, expected.Total), (body.PageNumber, body.Skip, body.Total));
        var range = Assert.IsType<BoundsResponse>(Assert.IsType<OkObjectResult>(bounds).Value);
        var created = items.Select(i => i.CreateDate).ToList();
        Assert.Equal((created.Max(), created.Min()), (range.First!.Value, range.Last!.Value)); // descending: newest first
    }

    // The search index need not return a filtered list in the requested date direction; a month jump must land where
    // the month is in the list the editor sees, whatever order that is.
    [Theory]
    [InlineData("createDate", Direction.Ascending)]
    [InlineData("createDate", Direction.Descending)]
    [InlineData("updateDate", Direction.Descending)]
    public async Task Month_jump_in_a_filtered_list_lands_on_the_month_in_list_order(string orderBy, Direction direction)
    {
        const string filter = "report";
        const int pageSize = 3;
        var items = (await Reader().ReadMediaAsync(site.MonthsMediaFolder.Key, null, orderBy, direction, filter)).Items;
        var dates = UmbracoListReader.Items(items, orderBy, null).Select(i => i.Date!.Value).ToList();
        var controller = Controller(allow: true);
        output.WriteLine($"{orderBy} {direction}: {string.Join(", ", dates.Select(d => d.ToString("yyyy-MM-dd")))}");

        Assert.Equal(ListSiteFixture.Reports, items.Count);
        for (var month = new DateTime(2019, 11, 1); month <= new DateTime(2021, 6, 1); month = month.AddMonths(1))
        {
            var result = await controller.JumpMedia(
                CancellationToken.None, site.MonthsMediaFolder.Key, orderBy, direction, filter, pageSize: pageSize, year: month.Year, month: month.Month);
            var body = Assert.IsType<JumpResponse>(Assert.IsType<OkObjectResult>(result).Value);

            Assert.Equal(items.Count, body.Total);
            var first = dates.FindIndex(d => d.Year == month.Year && d.Month == month.Month);
            if (first >= 0)
            {
                Assert.True(first / pageSize + 1 == body.PageNumber, $"{month:yyyy-MM}: first at {first}, landed on page {body.PageNumber}");
            }
            else
            {
                // No item in the month: the item nearest to it when the rows are not in date order
                var expected = JumpSearch.FindInList(UmbracoListReader.Items(items, orderBy, null), new MonthTarget(month.Year, month.Month), direction == Direction.Descending, pageSize);
                Assert.Equal(expected.PageNumber, body.PageNumber);
            }
        }

        var bounds = await controller.BoundsMedia(CancellationToken.None, site.MonthsMediaFolder.Key, orderBy, direction, filter);
        var range = Assert.IsType<BoundsResponse>(Assert.IsType<OkObjectResult>(bounds).Value);
        var ends = direction == Direction.Descending ? (dates.Max(), dates.Min()) : (dates.Min(), dates.Max());
        Assert.Equal(ends, (range.First!.Value, range.Last!.Value));
    }

    [Theory]
    [InlineData(2024, 13)]
    [InlineData(2024, 0)]
    [InlineData(0, 5)]
    [InlineData(9999, 1)]
    public async Task Invalid_month_or_year_is_400_before_anything_else(int year, int month)
    {
        // Authorization would refuse: the target is checked first
        var controller = Controller(allow: false);

        var document = await controller.JumpDocument(CancellationToken.None, Guid.NewGuid(), "createDate", year: year, month: month);
        var media = await controller.JumpMedia(CancellationToken.None, null, "createDate", year: year, month: month);

        AssertError("invalid-target", document);
        AssertError("invalid-target", media);
    }

    [Fact]
    public async Task No_browse_permission_is_403()
    {
        var controller = Controller(allow: false);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<StatusCodeResult>(
            await controller.JumpDocument(CancellationToken.None, site.InvariantFolder.Key, "name", letter: "A")).StatusCode);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<StatusCodeResult>(
            await controller.BoundsDocument(CancellationToken.None, site.InvariantFolder.Key, "createDate")).StatusCode);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<StatusCodeResult>(
            await controller.JumpMedia(CancellationToken.None, site.MediaFolder.Key, "name", letter: "A")).StatusCode);
    }

    [Theory]
    [InlineData("published", "M", null, "OrderByNotPartOfCollectionConfiguration")]
    [InlineData("sortOrder", "M", null, "unsupported-order")]
    [InlineData("createDate", "M", null, "invalid-target")]
    [InlineData("name", null, 2021, "invalid-target")]
    public async Task Requests_the_list_cannot_answer_are_400(string orderBy, string? letter, int? year, string error)
    {
        var result = await Controller(allow: true).JumpDocument(
            CancellationToken.None, site.InvariantFolder.Key, orderBy, letter: letter, year: year, month: year is null ? null : 3);

        AssertError(error, result);
    }

    [Fact]
    public async Task Unknown_parent_is_400_with_Umbraco_status()
    {
        var result = await Controller(allow: true).BoundsDocument(CancellationToken.None, Guid.NewGuid(), "createDate");

        AssertError("ContentNotFound", result);
    }

    [Fact]
    public async Task Bounds_for_an_order_without_dates_are_empty()
    {
        var result = await Controller(allow: true).BoundsDocument(CancellationToken.None, site.InvariantFolder.Key, "sortOrder");

        var range = Assert.IsType<BoundsResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Null(range.First);
        Assert.Null(range.Last);
    }

    [Fact]
    public async Task Api_document_lists_the_jump_responses()
    {
        using var client = site.Site.CreateClient();
        using var response = await client.GetAsync("/umbraco/openapi/dynamicdave-listnavigator.json");
        var text = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text[..Math.Min(text.Length, 500)]}");
        using var document = JsonDocument.Parse(text);
        var paths = document.RootElement.GetProperty("paths");
        foreach (var (path, method) in new[]
                 {
                     ("/umbraco/dynamicdave-listnavigator/api/v1/jump/document/{parentKey}", "get"),
                     ("/umbraco/dynamicdave-listnavigator/api/v1/jump/media", "get"),
                     ("/umbraco/dynamicdave-listnavigator/api/v1/bounds/document/{parentKey}", "get"),
                     ("/umbraco/dynamicdave-listnavigator/api/v1/bounds/media", "get"),
                 })
        {
            var responses = paths.GetProperty(path).GetProperty(method).GetProperty("responses");
            Assert.True(responses.TryGetProperty("200", out _), path);
            Assert.True(responses.TryGetProperty("400", out _), path);
            Assert.True(responses.TryGetProperty("403", out _), path);
        }
    }

    private static void AssertError(string code, IActionResult result)
        => Assert.Equal(code, Assert.IsType<ErrorResponse>(Assert.IsType<BadRequestObjectResult>(result).Value).Error);

    private UmbracoListReader Reader() => new(
        site.Services.GetRequiredService<IContentListViewService>(),
        site.Services.GetRequiredService<IMediaListViewService>(),
        site.Admin);

    private ListNavigatorController Controller(bool allow)
    {
        var scope = site.Services.CreateScope();
        var controller = ActivatorUtilities.CreateInstance<ListNavigatorController>(scope.ServiceProvider, new FixedAuthorization(allow));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider, User = new ClaimsPrincipal(new ClaimsIdentity("test")) },
        };
        return controller;
    }

    private sealed class FixedAuthorization(bool allow) : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(allow ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName)
            => Task.FromResult(allow ? AuthorizationResult.Success() : AuthorizationResult.Failed());
    }
}
