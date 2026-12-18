using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>Reads one media item at a time from Umbraco's own list view. A null parent key is the media root.</summary>
public sealed class MediaListProbe(
    IMediaListViewService service,
    IUser user,
    Guid? parentKey,
    Guid? dataTypeKey,
    string orderBy,
    Direction direction,
    string? filter) : IListProbe
{
    public async Task<ProbePage> ReadAsync(int skip, CancellationToken ct)
    {
        var attempt = await service.GetListViewItemsByKeyAsync(
            user, parentKey, dataTypeKey, orderBy, direction, filter, skip, 1);

        if (!attempt.Success || attempt.Result is null)
        {
            throw new ListProbeException(attempt.Status.ToString());
        }

        var items = attempt.Result.Items;
        var media = items.Items.FirstOrDefault();
        if (media is null)
        {
            return new ProbePage(items.Total, null);
        }

        DateTime? date = orderBy switch
        {
            "createDate" => media.CreateDate,
            "updateDate" => media.UpdateDate,
            _ => null,
        };

        return new ProbePage(items.Total, new ListProbeItem(media.Name, date));
    }
}
