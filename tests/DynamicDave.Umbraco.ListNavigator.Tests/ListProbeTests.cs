using DynamicDave.Umbraco.ListNavigator.Jump;
using DynamicDave.Umbraco.ListNavigator.Tests.Fakes;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services.OperationStatus;
using Umbraco.Cms.Core.Strings;

namespace DynamicDave.Umbraco.ListNavigator.Tests;

public class ListProbeTests
{
    private static readonly IShortStringHelper Helper = new DefaultShortStringHelper(new DefaultShortStringHelperConfig());

    private static IUser NewUser() => new User(new GlobalSettings());

    private static IContent NewContent()
    {
        var type = new ContentType(Helper, -1) { Alias = "product", Variations = ContentVariation.Culture };
        var content = new Content("Apple", -1, type)
        {
            CreateDate = new DateTime(2020, 1, 2),
            UpdateDate = new DateTime(2021, 3, 4),
        };
        content.SetCultureName("Appel", "nl-NL");
        return content;
    }

    private static IMedia NewMedia()
    {
        var type = new MediaType(Helper, -1) { Alias = "image" };
        return new Media("Photo", -1, type)
        {
            CreateDate = new DateTime(2020, 1, 2),
            UpdateDate = new DateTime(2021, 3, 4),
        };
    }

    [Fact]
    public async Task Document_probe_reads_culture_name_and_dates()
    {
        var service = new FakeContentListViewService { Item = NewContent(), Total = 7 };

        var byName = await new DocumentListProbe(service, NewUser(), Guid.NewGuid(), null, "name", "nl-NL", Direction.Ascending, null)
            .ReadAsync(0, default);
        Assert.Equal(7, byName.Total);
        Assert.Equal("Appel", byName.Item!.Name);

        var noCulture = await new DocumentListProbe(service, NewUser(), Guid.NewGuid(), null, "name", null, Direction.Ascending, null)
            .ReadAsync(0, default);
        Assert.Equal("Apple", noCulture.Item!.Name);

        var unknownCulture = await new DocumentListProbe(service, NewUser(), Guid.NewGuid(), null, "name", "de-DE", Direction.Ascending, null)
            .ReadAsync(0, default);
        Assert.Equal("Apple", unknownCulture.Item!.Name);

        var created = await new DocumentListProbe(service, NewUser(), Guid.NewGuid(), null, "createDate", null, Direction.Ascending, null)
            .ReadAsync(0, default);
        Assert.Equal(new DateTime(2020, 1, 2), created.Item!.Date);

        var updated = await new DocumentListProbe(service, NewUser(), Guid.NewGuid(), null, "updateDate", null, Direction.Ascending, null)
            .ReadAsync(0, default);
        Assert.Equal(new DateTime(2021, 3, 4), updated.Item!.Date);

        var other = await new DocumentListProbe(service, NewUser(), Guid.NewGuid(), null, "sortOrder", null, Direction.Ascending, null)
            .ReadAsync(0, default);
        Assert.Null(other.Item!.Date);
    }

    [Fact]
    public async Task Document_probe_passes_all_arguments_through()
    {
        var service = new FakeContentListViewService { Item = NewContent() };
        var user = NewUser();
        var parent = Guid.NewGuid();
        var dataType = Guid.NewGuid();

        await new DocumentListProbe(service, user, parent, dataType, "name", "nl-NL", Direction.Descending, "app")
            .ReadAsync(123, default);

        var call = service.Last!.Value;
        Assert.Same(user, call.User);
        Assert.Equal(parent, call.Key);
        Assert.Equal(dataType, call.DataType);
        Assert.Equal("name", call.OrderBy);
        Assert.Equal("nl-NL", call.Culture);
        Assert.Equal(Direction.Descending, call.Direction);
        Assert.Equal("app", call.Filter);
        Assert.Equal(123, call.Skip);
        Assert.Equal(1, call.Take);
    }

    [Fact]
    public async Task Document_probe_returns_null_item_when_out_of_range()
    {
        var service = new FakeContentListViewService { Item = null, Total = 3 };
        var page = await new DocumentListProbe(service, NewUser(), Guid.NewGuid(), null, "name", null, Direction.Ascending, null)
            .ReadAsync(5, default);
        Assert.Equal(3, page.Total);
        Assert.Null(page.Item);
    }

    [Fact]
    public async Task Probe_throws_status_on_failure()
    {
        var content = new FakeContentListViewService { Status = ContentCollectionOperationStatus.OrderByNotPartOfCollectionConfiguration };
        var ex = await Assert.ThrowsAsync<ListProbeException>(() =>
            new DocumentListProbe(content, NewUser(), Guid.NewGuid(), null, "published", null, Direction.Ascending, null).ReadAsync(0, default));
        Assert.Equal("OrderByNotPartOfCollectionConfiguration", ex.Status);

        var media = new FakeMediaListViewService { Status = ContentCollectionOperationStatus.ContentNotFound };
        var mex = await Assert.ThrowsAsync<ListProbeException>(() =>
            new MediaListProbe(media, NewUser(), Guid.NewGuid(), null, "name", Direction.Ascending, null).ReadAsync(0, default));
        Assert.Equal("ContentNotFound", mex.Status);
    }

    [Fact]
    public async Task Media_probe_allows_root()
    {
        var service = new FakeMediaListViewService { Item = NewMedia(), Total = 9 };

        var page = await new MediaListProbe(service, NewUser(), null, null, "createDate", Direction.Descending, "x")
            .ReadAsync(4, default);

        Assert.Null(service.Last!.Value.Key);
        Assert.Equal(Direction.Descending, service.Last.Value.Direction);
        Assert.Equal("x", service.Last.Value.Filter);
        Assert.Equal(4, service.Last.Value.Skip);
        Assert.Equal(1, service.Last.Value.Take);
        Assert.Equal(9, page.Total);
        Assert.Equal("Photo", page.Item!.Name);
        Assert.Equal(new DateTime(2020, 1, 2), page.Item.Date);
    }
}
