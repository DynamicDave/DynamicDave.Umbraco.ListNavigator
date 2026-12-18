using Asp.Versioning;
using DynamicDave.Umbraco.ListNavigator.Jump;
using DynamicDave.Umbraco.ListNavigator.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Actions;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Security.Authorization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Extensions;

namespace DynamicDave.Umbraco.ListNavigator.Controllers;

/// <summary>
/// Settings, jump pages and date bounds for the list navigator. The jump and bounds actions read through
/// Umbraco's own list view services, so sorting, filtering and the user's permissions are the list's own.
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(GroupName = "ListNavigator")]
public class ListNavigatorController(
    IOptionsMonitor<ListNavigatorOptions> options,
    IContentListViewService contentListView,
    IMediaListViewService mediaListView,
    IBackOfficeSecurityAccessor security,
    IAuthorizationService authorizationService) : DynamicDaveUmbracoListNavigatorApiControllerBase
{
    [HttpGet("settings")]
    [Authorize(Policy = AuthorizationPolicies.BackOfficeAccess)]
    [ProducesResponseType<SettingsResponse>(StatusCodes.Status200OK)]
    public IActionResult Settings() => Ok(SettingsResponse.From(options.CurrentValue));

    // Policy as ByKeyDocumentCollectionController.ByKey in Umbraco 17.0.0 (inherited from DocumentCollectionControllerBase):
    // TreeAccessDocuments. That controller has no resource check; the browse check on the parent is the one of
    // ByKeyDocumentController.ByKey (17.0.0), so a user without access to the folder gets 403 instead of a total.
    [HttpGet("jump/document/{parentKey:guid}")]
    [Authorize(Policy = AuthorizationPolicies.TreeAccessDocuments)]
    [ProducesResponseType<JumpResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest)]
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

        var probe = new DocumentListProbe(
            contentListView, CurrentUser(), parentKey, dataTypeId, orderBy, orderCulture, orderDirection, filter);
        return await RunJump(probe, target, orderDirection, pageSize, cancellationToken);
    }

    // Policy as ByKeyMediaCollectionController.ByKey in Umbraco 17.0.0 (inherited from MediaCollectionControllerBase):
    // SectionAccessMedia. That controller has no resource check; the one on a given parent is the one of
    // ByKeyMediaController.ByKey (17.0.0). The media root has no resource to check; the list view service
    // only returns what the user's start nodes allow.
    [HttpGet("jump/media")]
    [Authorize(Policy = AuthorizationPolicies.SectionAccessMedia)]
    [ProducesResponseType<JumpResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest)]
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

        var probe = new MediaListProbe(mediaListView, CurrentUser(), parentKey, dataTypeId, orderBy, orderDirection, filter);
        return await RunJump(probe, target, orderDirection, pageSize, cancellationToken);
    }

    [HttpGet("bounds/document/{parentKey:guid}")]
    [Authorize(Policy = AuthorizationPolicies.TreeAccessDocuments)]
    [ProducesResponseType<BoundsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest)]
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

        var probe = new DocumentListProbe(
            contentListView, CurrentUser(), parentKey, dataTypeId, orderBy, orderCulture, orderDirection, filter);
        return await RunBounds(probe, cancellationToken);
    }

    [HttpGet("bounds/media")]
    [Authorize(Policy = AuthorizationPolicies.SectionAccessMedia)]
    [ProducesResponseType<BoundsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest)]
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

        var probe = new MediaListProbe(mediaListView, CurrentUser(), parentKey, dataTypeId, orderBy, orderDirection, filter);
        return await RunBounds(probe, cancellationToken);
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

    private IUser CurrentUser()
        => security.BackOfficeSecurity?.CurrentUser ?? throw new InvalidOperationException("No backoffice user found");

    private async Task<IActionResult> RunJump(
        IListProbe probe, JumpTarget target, Direction direction, int pageSize, CancellationToken ct)
    {
        try
        {
            var result = await JumpSearch.FindAsync(probe, target, direction == Direction.Descending, pageSize, ct);
            return Ok(new JumpResponse { PageNumber = result.PageNumber, Skip = result.Skip, Total = result.Total });
        }
        catch (ListProbeException ex)
        {
            return Error(ex.Status);
        }
    }

    private async Task<IActionResult> RunBounds(IListProbe probe, CancellationToken ct)
    {
        try
        {
            var first = await probe.ReadAsync(0, ct);
            if (first.Total <= 0)
            {
                return Ok(new BoundsResponse());
            }

            var last = first.Total == 1 ? first : await probe.ReadAsync((int)(first.Total - 1), ct);
            return Ok(new BoundsResponse { First = first.Item?.Date, Last = last.Item?.Date });
        }
        catch (ListProbeException ex)
        {
            return Error(ex.Status);
        }
    }
}
