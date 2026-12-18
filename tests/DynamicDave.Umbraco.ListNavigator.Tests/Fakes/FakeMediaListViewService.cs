using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;

namespace DynamicDave.Umbraco.ListNavigator.Tests.Fakes;

internal sealed class FakeMediaListViewService : IMediaListViewService
{
    public IMedia? Item { get; set; }

    public long Total { get; set; } = 1;

    public ContentCollectionOperationStatus Status { get; set; } = ContentCollectionOperationStatus.Success;

    public (Guid? Key, string OrderBy, Direction Direction, string? Filter, int Skip, int Take)? Last { get; private set; }

    public Task<Attempt<ListViewPagedModel<IMedia>?, ContentCollectionOperationStatus>> GetListViewItemsByKeyAsync(
        IUser user, Guid? key, Guid? dataTypeKey, string orderBy, Direction orderDirection,
        string? filter, int skip, int take)
    {
        Last = (key, orderBy, orderDirection, filter, skip, take);
        if (Status != ContentCollectionOperationStatus.Success)
        {
            return Task.FromResult(Attempt.FailWithStatus<ListViewPagedModel<IMedia>?, ContentCollectionOperationStatus>(Status, null));
        }

        var model = new ListViewPagedModel<IMedia>
        {
            Items = new PagedModel<IMedia>(Total, Item is null ? [] : [Item]),
            ListViewConfiguration = new ListViewConfiguration(),
        };
        return Task.FromResult(Attempt.SucceedWithStatus<ListViewPagedModel<IMedia>?, ContentCollectionOperationStatus>(Status, model));
    }
}
