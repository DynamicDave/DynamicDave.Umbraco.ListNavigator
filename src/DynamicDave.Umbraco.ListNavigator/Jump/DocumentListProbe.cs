using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>Reads one document at a time from Umbraco's own list view, so sorting, filtering and permissions match the list.</summary>
public sealed class DocumentListProbe(
    IContentListViewService service,
    IUser user,
    Guid parentKey,
    Guid? dataTypeKey,
    string orderBy,
    string? orderCulture,
    Direction direction,
    string? filter) : IListProbe
{
    public async Task<ProbePage> ReadAsync(int skip, CancellationToken ct)
    {
        var attempt = await service.GetListViewItemsByKeyAsync(
            user, parentKey, dataTypeKey, orderBy, orderCulture, direction, filter, skip, 1);

        if (!attempt.Success || attempt.Result is null)
        {
            throw new ListProbeException(attempt.Status.ToString());
        }

        var items = attempt.Result.Items;
        var content = items.Items.FirstOrDefault();
        if (content is null)
        {
            return new ProbePage(items.Total, null);
        }

        var name = string.IsNullOrEmpty(orderCulture)
            ? content.Name
            : content.GetCultureName(orderCulture) ?? content.Name;

        DateTime? date = orderBy switch
        {
            "createDate" => content.CreateDate,
            "updateDate" => content.UpdateDate,
            _ => null,
        };

        return new ProbePage(items.Total, new ListProbeItem(name, date));
    }
}
