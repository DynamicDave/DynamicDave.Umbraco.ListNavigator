using DynamicDave.Umbraco.ListNavigator.Jump;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;

namespace DynamicDave.Umbraco.ListNavigator.IntegrationTests;

/// <summary>
/// The reference: what Umbraco's own list view services return for a list, read through
/// <see cref="IContentListViewService"/> / <see cref="IMediaListViewService"/> exactly as the backoffice collection does.
/// </summary>
internal sealed class UmbracoListReader(IContentListViewService documents, IMediaListViewService media, IUser user)
{
    public async Task<(string? Status, List<IContentBase> Items)> ReadDocumentsAsync(
        Guid parentKey, Guid? dataTypeKey, string orderBy, string? culture, Direction direction, string? filter)
    {
        var attempt = await documents.GetListViewItemsByKeyAsync(user, parentKey, dataTypeKey, orderBy, culture, direction, filter, 0, 1000);
        return attempt.Success
            ? (null, attempt.Result!.Items.Items.Cast<IContentBase>().ToList())
            : (attempt.Status.ToString(), []);
    }

    public async Task<(string? Status, List<IContentBase> Items)> ReadMediaAsync(
        Guid? parentKey, Guid? dataTypeKey, string orderBy, Direction direction, string? filter)
    {
        var attempt = await media.GetListViewItemsByKeyAsync(user, parentKey, dataTypeKey, orderBy, direction, filter, 0, 1000);
        return attempt.Success
            ? (null, attempt.Result!.Items.Items.Cast<IContentBase>().ToList())
            : (attempt.Status.ToString(), []);
    }

    /// <summary>The list as JumpSearch sees it through the old per-position probes: name (culture name first) and the sort date.</summary>
    public static IListProbe Probe(IReadOnlyList<IContentBase> items, string orderBy, string? culture)
        => new ItemsProbe(Items(items, orderBy, culture));

    /// <summary>The list in Umbraco's order as <see cref="JumpSearch.FindInList"/> takes it: name (culture name first) and the sort date.</summary>
    public static List<ListProbeItem> Items(IReadOnlyList<IContentBase> items, string orderBy, string? culture)
        => items.Select(i => new ListProbeItem(
            !string.IsNullOrEmpty(culture) && i is IContent c ? c.GetCultureName(culture) ?? c.Name : i.Name,
            orderBy switch
            {
                "createDate" => i.CreateDate,
                "updateDate" => i.UpdateDate,
                _ => null,
            })).ToList();

    private sealed class ItemsProbe(List<ListProbeItem> items) : IListProbe
    {
        public Task<ProbePage> ReadAsync(int skip, CancellationToken ct)
            => Task.FromResult(new ProbePage(items.Count, skip < items.Count ? items[skip] : null));
    }
}
