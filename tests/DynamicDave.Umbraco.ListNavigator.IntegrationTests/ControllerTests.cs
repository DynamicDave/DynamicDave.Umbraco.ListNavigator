using System.Security.Claims;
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
public sealed class ControllerTests(ListSiteFixture site)
{
    private const int PageSize = 7;

    [Fact]
    public async Task Jump_returns_the_page_of_the_letter()
    {
        var items = (await Reader().ReadDocumentsAsync(site.InvariantFolder.Key, null, "name", null, Direction.Ascending, null)).Items;
        var expected = await JumpSearch.FindAsync(UmbracoListReader.Probe(items, "name", null), new LetterTarget('M'), false, PageSize, CancellationToken.None);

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

    [SwaggerDocumentFact]
    public async Task Api_document_lists_the_jump_responses()
    {
        using var client = site.Site.CreateClient();
        using var response = await client.GetAsync("/umbraco/swagger/dynamicdave-listnavigator/swagger.json");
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
