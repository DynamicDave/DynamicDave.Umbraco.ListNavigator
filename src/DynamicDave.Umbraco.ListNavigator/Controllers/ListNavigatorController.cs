using Asp.Versioning;
using DynamicDave.Umbraco.ListNavigator.Jump;
using DynamicDave.Umbraco.ListNavigator.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Actions;
using Umbraco.Cms.Core.Security.Authorization;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Extensions;

namespace DynamicDave.Umbraco.ListNavigator.Controllers;

/// <summary>
/// Settings, jump pages and date bounds for the list navigator. The jump and bounds actions check the request the
/// way Umbraco's list view services do and then read the list with <see cref="JumpListQuery"/>, in Umbraco's order.
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(GroupName = "ListNavigator")]
public class ListNavigatorController(
    IOptionsMonitor<ListNavigatorOptions> options,
    JumpListResolver resolver,
    JumpListQuery query,
    IAuthorizationService authorizationService) : DynamicDaveUmbracoListNavigatorApiControllerBase
{
    [HttpGet("settings")]
    [Authorize(Policy = AuthorizationPolicies.BackOfficeAccess)]
    [ProducesResponseType<SettingsResponse>(StatusCodes.Status200OK)]
    public IActionResult Settings() => Ok(SettingsResponse.From(options.CurrentValue));

    // Policy as ByKeyDocumentCollectionController.ByKey in Umbraco 17.0.0 (inherited from DocumentCollectionControllerBase):
    // TreeAccessDocuments. That controller has no resource check; the browse check on the parent is the one of
    // ByKeyDocumentController.ByKey (17.0.0), so a user without access to the folder gets 403 instead of a total.
    // Umbraco filters the items of a page by permission after paging, so positions do not depend on the user.
    [HttpGet("jump/document/{parentKey:guid}")]
    [Authorize(Policy = AuthorizationPolicies.TreeAccessDocuments)]
    [ProducesResponseType<JumpResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> JumpDocument(
        CancellationToken cancellationToken,
        Guid parentKey,
        string orderBy = "updateDate",
        Direction orderDirection = Direction.Ascending,
        string? orderCulture = null,
        string? filter = null,
        Guid? dataTypeId = null,
        int pageSize = 50,
        string? letter = null,
        int? year = null,
        int? month = null)
    {
        var target = JumpRequest.Parse(pageSize, letter, year, month, out var error);
        if (target is null)
        {
            return Error(error!);
        }

        if (!await CanBrowseDocument(parentKey))
        {
            return Forbidden();
        }

        var resolved = await resolver.ResolveDocumentAsync(parentKey, dataTypeId, orderBy, orderCulture, orderDirection, filter);
        return await RunJump(resolved, target, pageSize, cancellationToken);
    }

    // Policy as ByKeyMediaCollectionController.ByKey in Umbraco 17.0.0 (inherited from MediaCollectionControllerBase):
    // SectionAccessMedia. That controller has no resource check; the one on a given parent is the one of
    // ByKeyMediaController.ByKey (17.0.0). The media root has no resource to check.
    [HttpGet("jump/media")]
    [Authorize(Policy = AuthorizationPolicies.SectionAccessMedia)]
    [ProducesResponseType<JumpResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> JumpMedia(
        CancellationToken cancellationToken,
        Guid? parentKey = null,
        string orderBy = "updateDate",
        Direction orderDirection = Direction.Ascending,
        string? filter = null,
        Guid? dataTypeId = null,
        int pageSize = 50,
        string? letter = null,
        int? year = null,
        int? month = null)
    {
        var target = JumpRequest.Parse(pageSize, letter, year, month, out var error);
        if (target is null)
        {
            return Error(error!);
        }

        if (!await CanBrowseMedia(parentKey))
        {
            return Forbidden();
        }

        var resolved = await resolver.ResolveMediaAsync(parentKey, dataTypeId, orderBy, orderDirection, filter);
        return await RunJump(resolved, target, pageSize, cancellationToken);
    }

    [HttpGet("bounds/document/{parentKey:guid}")]
    [Authorize(Policy = AuthorizationPolicies.TreeAccessDocuments)]
    [ProducesResponseType<BoundsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> BoundsDocument(
        CancellationToken cancellationToken,
        Guid parentKey,
        string orderBy = "updateDate",
        Direction orderDirection = Direction.Ascending,
        string? orderCulture = null,
        string? filter = null,
        Guid? dataTypeId = null)
    {
        if (!await CanBrowseDocument(parentKey))
        {
            return Forbidden();
        }

        var resolved = await resolver.ResolveDocumentAsync(parentKey, dataTypeId, orderBy, orderCulture, orderDirection, filter);
        return await RunBounds(resolved, cancellationToken);
    }

    [HttpGet("bounds/media")]
    [Authorize(Policy = AuthorizationPolicies.SectionAccessMedia)]
    [ProducesResponseType<BoundsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> BoundsMedia(
        CancellationToken cancellationToken,
        Guid? parentKey = null,
        string orderBy = "updateDate",
        Direction orderDirection = Direction.Ascending,
        string? filter = null,
        Guid? dataTypeId = null)
    {
        if (!await CanBrowseMedia(parentKey))
        {
            return Forbidden();
        }

        var resolved = await resolver.ResolveMediaAsync(parentKey, dataTypeId, orderBy, orderDirection, filter);
        return await RunBounds(resolved, cancellationToken);
    }

    private async Task<bool> CanBrowseDocument(Guid key)
        => (await authorizationService.AuthorizeResourceAsync(
            User,
            ContentPermissionResource.WithKeys(ActionBrowse.ActionLetter, key),
            AuthorizationPolicies.ContentPermissionByResource)).Succeeded;

    private async Task<bool> CanBrowseMedia(Guid? key)
        => key is not { } parent
           || (await authorizationService.AuthorizeResourceAsync(
               User,
               MediaPermissionResource.WithKeys(parent),
               AuthorizationPolicies.MediaPermissionByResource)).Succeeded;

    private async Task<IActionResult> RunJump(JumpListResolution resolved, JumpTarget target, int pageSize, CancellationToken ct)
    {
        if (resolved.List is not { } list)
        {
            return Error(resolved.Error!);
        }

        // An order the list accepts but the jump bar has no jumps for (sort order, a custom property)
        if (list.Field is not { } field)
        {
            return Error(UnsupportedOrder);
        }

        if (!ListJump.Fits(target, field))
        {
            return Error(InvalidTarget);
        }

        var result = await ListJump.FindAsync(query, list, target, pageSize, ct);
        return Ok(new JumpResponse { PageNumber = result.PageNumber, Skip = result.Skip, Total = result.Total });
    }

    private async Task<IActionResult> RunBounds(JumpListResolution resolved, CancellationToken ct)
    {
        if (resolved.List is not { } list)
        {
            return Error(resolved.Error!);
        }

        var (first, last) = await ListJump.BoundsAsync(query, list, ct);
        return Ok(new BoundsResponse { First = first, Last = last });
    }

    private const string UnsupportedOrder = "unsupported-order";

    private const string InvalidTarget = "invalid-target";
}
