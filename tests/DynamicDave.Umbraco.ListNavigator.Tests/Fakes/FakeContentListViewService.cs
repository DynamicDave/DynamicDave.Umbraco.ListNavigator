using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;

namespace DynamicDave.Umbraco.ListNavigator.Tests.Fakes;

internal sealed class FakeContentListViewService : IContentListViewService
{
    public IContent? Item { get; set; }

    public long Total { get; set; } = 1;

    public ContentCollectionOperationStatus Status { get; set; } = ContentCollectionOperationStatus.Success;

    public (IUser User, Guid Key, Guid? DataType, string OrderBy, string? Culture, Direction Direction, string? Filter, int Skip, int Take)? Last { get; private set; }

    public Task<Attempt<ListViewPagedModel<IContent>?, ContentCollectionOperationStatus>> GetListViewItemsByKeyAsync(
        IUser user, Guid key, Guid? dataTypeKey, string orderBy, string? orderCulture, Direction orderDirection,
        string? filter, int skip, int take)
    {
        Last = (user, key, dataTypeKey, orderBy, orderCulture, orderDirection, filter, skip, take);
        if (Status != ContentCollectionOperationStatus.Success)
        {
            return Task.FromResult(Attempt.FailWithStatus<ListViewPagedModel<IContent>?, ContentCollectionOperationStatus>(Status, null));
        }

        var model = new ListViewPagedModel<IContent>
        {
            Items = new PagedModel<IContent>(Total, Item is null ? [] : [Item]),
            ListViewConfiguration = new ListViewConfiguration(),
        };
        return Task.FromResult(Attempt.SucceedWithStatus<ListViewPagedModel<IContent>?, ContentCollectionOperationStatus>(Status, model));
    }
}
