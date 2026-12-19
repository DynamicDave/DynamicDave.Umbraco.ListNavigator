using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core;
using UmbConstants = Umbraco.Cms.Core.Constants;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;


namespace DynamicDave.Umbraco.ListNavigator.IntegrationTests;

/// <summary>
/// One booted TestSite for the whole run, with list views made for these tests: an invariant folder whose children
/// have names that do not start with a plain capital, tied create dates and a mix of published and draft items; a
/// culture-variant folder (en-US and nl-NL names, some without a Dutch name, some invariant children); a media folder.
/// </summary>
[CollectionDefinition(Name)]
public sealed class ListSiteCollection : ICollectionFixture<ListSiteFixture>
{
    public const string Name = "List site";
}

public sealed class ListSiteFixture : IAsyncLifetime
{
    public static readonly string[] OddNames =
    [
        "Apple", "apple pie", "Éclair", "éclair au chocolat", "Ünder", "ijs", "IJsvogel", "3D-printer", "7 wonders",
        "\"Quoted\" edition", "'Single' edition", "_underscore", "(bracket)", "Ørsted", "çedilla", "Zebra", "zebra crossing",
        "Mango", "mango lassi", "Banana", "Ångström", "Œuvre", "ß-test", "123", "Ñandú", "aardvark", "M&M", "#hash", "Z", "a",
        "Kiwi", "kiwi 2", "Lemon", "Óscar", "Ísland", "Yuzu", "Xigua", "Wasabi", "Vanilla", "Umami",
    ];

    private static readonly Guid SuperUser = UmbConstants.Security.SuperUserKey;

    public SiteFactory Site { get; } = new();

    public IServiceProvider Services => Site.Services;

    public IUser Admin { get; private set; } = null!;

    public IContent InvariantFolder { get; private set; } = null!;

    public IContent VariantFolder { get; private set; } = null!;

    /// <summary>A document that is not a collection (its type has no list view).</summary>
    public IContent PlainDocument { get; private set; } = null!;

    public IMedia MediaFolder { get; private set; } = null!;

    /// <summary>
    /// A media list whose "Report" items span many months (one or two a month), created out of date order, plus two that
    /// do not match "report".
    /// </summary>
    public IMedia MonthsMediaFolder { get; private set; } = null!;

    public const int Reports = 24;

    public Guid ListViewDataTypeKey { get; private set; }

    public async Task InitializeAsync()
    {
        await Site.BootAsync();
        Admin = (await Services.GetRequiredService<IUserService>().GetAsync(SuperUser))!;

        var languages = Services.GetRequiredService<ILanguageService>();
        if (await languages.GetAsync("nl-NL") is null)
        {
            await languages.CreateAsync(new Language("nl-NL", "Dutch"), SuperUser);
        }

        var listView = await CreateListViewAsync(UmbConstants.DataTypes.Guids.ListViewContentGuid, "Test content list view");
        ListViewDataTypeKey = listView.Key;
        var mediaListView = await CreateListViewAsync(UmbConstants.DataTypes.Guids.ListViewMediaGuid, "Test media list view");

        var helper = Services.GetRequiredService<IShortStringHelper>();
        var contentTypes = Services.GetRequiredService<IContentTypeService>();
        var item = new ContentType(helper, UmbConstants.System.Root) { Alias = "lnItem", Name = "Item" };
        Check(await contentTypes.CreateAsync(item, SuperUser));
        var variantItem = new ContentType(helper, UmbConstants.System.Root) { Alias = "lnVariantItem", Name = "Variant item", Variations = ContentVariation.Culture };
        Check(await contentTypes.CreateAsync(variantItem, SuperUser));
        var folder = new ContentType(helper, UmbConstants.System.Root)
        {
            Alias = "lnFolder",
            Name = "Folder",
            AllowedAsRoot = true,
            ListView = listView.Key,
            AllowedContentTypes = [new ContentTypeSort(item.Key, 0, item.Alias), new ContentTypeSort(variantItem.Key, 1, variantItem.Alias)],
        };
        Check(await contentTypes.CreateAsync(folder, SuperUser));
        var plain = new ContentType(helper, UmbConstants.System.Root) { Alias = "lnPlain", Name = "Plain", AllowedAsRoot = true };
        Check(await contentTypes.CreateAsync(plain, SuperUser));

        var content = Services.GetRequiredService<IContentService>();
        PlainDocument = content.Create("Plain page", UmbConstants.System.Root, plain.Alias);
        content.Save(PlainDocument);

        InvariantFolder = content.Create("Invariant folder", UmbConstants.System.Root, folder.Alias);
        content.Save(InvariantFolder);
        content.Publish(InvariantFolder, ["*"]);
        var start = new DateTime(2021, 3, 1, 8, 0, 0);
        IContent? lastInvariantChild = null;
        for (var i = 0; i < OddNames.Length; i++)
        {
            var child = content.Create(OddNames[i], InvariantFolder, item.Alias);
            lastInvariantChild = child;
            // Every fifth item shares its create date with the one before it, to test the id tie-break
            child.CreateDate = start.AddDays(i % 5 == 4 ? i - 1 : i);
            content.Save(child);
            if (i % 3 != 0)
            {
                content.Publish(child, ["*"]);
            }

            if (i % 7 == 0)
            {
                content.Save(child); // an extra version
            }
        }

        VariantFolder = content.Create("Variant folder", UmbConstants.System.Root, folder.Alias);
        content.Save(VariantFolder);
        content.Publish(VariantFolder, ["*"]);
        var english = new[] { "Apple", "Banana", "Cherry", "Date", "Elderberry", "Fig", "Grape", "Éclair", "kiwi", "3 lemons", "Mango", "Nectarine" };
        var dutch = new[] { "Appel", "Banaan", "Kers", null, "Vlierbes", "Vijg", "Druif", null, "Kiwi", "Drie citroenen", "Ölijf", "Zebravrucht" };
        for (var i = 0; i < english.Length; i++)
        {
            var child = content.Create(english[i], VariantFolder, variantItem.Alias);
            child.SetCultureName(english[i], "en-US");
            if (dutch[i] is { } nl)
            {
                child.SetCultureName(nl, "nl-NL");
            }

            child.CreateDate = start.AddHours(i * 13);
            content.Save(child);
            if (i % 2 == 0)
            {
                content.Publish(child, ["*"]);
            }
        }

        IContent? lastVariantChild = null;
        foreach (var name in new[] { "Invariant one", "invariant two", "Ôther" })
        {
            lastVariantChild = content.Create(name, VariantFolder, item.Alias);
            content.Save(lastVariantChild);
        }

        var mediaTypes = Services.GetRequiredService<IMediaTypeService>();
        var folderType = mediaTypes.Get(UmbConstants.Conventions.MediaTypes.Folder)!;
        var listFolder = new MediaType(helper, UmbConstants.System.Root)
        {
            Alias = "lnMediaFolder",
            Name = "List folder",
            AllowedAsRoot = true,
            ListView = mediaListView.Key,
            AllowedContentTypes = [new ContentTypeSort(folderType.Key, 0, folderType.Alias)],
        };
        Check(await mediaTypes.CreateAsync(listFolder, SuperUser));

        var media = Services.GetRequiredService<IMediaService>();
        MediaFolder = media.CreateMedia("Media list folder", UmbConstants.System.Root, listFolder.Alias);
        media.Save(MediaFolder);
        IMedia? lastMediaChild = null;
        for (var i = 0; i < 30; i++)
        {
            lastMediaChild = media.CreateMedia(OddNames[i], MediaFolder, UmbConstants.Conventions.MediaTypes.Folder);
            lastMediaChild.CreateDate = start.AddDays(i % 4 == 3 ? i - 1 : i);
            media.Save(lastMediaChild);
        }

        MonthsMediaFolder = media.CreateMedia("Months media folder", UmbConstants.System.Root, listFolder.Alias);
        media.Save(MonthsMediaFolder);
        IMedia? lastReport = null;
        for (var i = 0; i < Reports; i++)
        {
            lastReport = media.CreateMedia($"Report {i:00}", MonthsMediaFolder, UmbConstants.Conventions.MediaTypes.Folder);
            // Created out of date order (and out of name order), so neither the id nor the name gives the date order
            lastReport.CreateDate = new DateTime(2020, 1, 10, 9, 0, 0).AddDays((i * 7 % Reports) * 20);
            media.Save(lastReport);
        }

        foreach (var name in new[] { "Memo one", "Memo two" })
        {
            var memo = media.CreateMedia(name, MonthsMediaFolder, UmbConstants.Conventions.MediaTypes.Folder);
            memo.CreateDate = new DateTime(2020, 6, 1);
            media.Save(memo);
        }

        await WaitForSearchIndexAsync(lastInvariantChild!, lastVariantChild!, lastMediaChild!, lastReport!);
    }

    // Umbraco 19 filters list views through the search index, which it updates in the background. Wait until the last
    // child of each list can be found there (a GUID filter is a key lookup in the index), so filtered lists are complete.
    private async Task WaitForSearchIndexAsync(IContent lastInvariantChild, IContent lastVariantChild, IMedia lastMediaChild, IMedia lastReport)
    {
        var documents = Services.GetRequiredService<IContentListViewService>();
        var mediaList = Services.GetRequiredService<IMediaListViewService>();
        var deadline = DateTime.UtcNow.AddMinutes(1);
        while (true)
        {
            var found = 0;
            foreach (var (parent, child) in new[] { (InvariantFolder, lastInvariantChild), (VariantFolder, lastVariantChild) })
            {
                var attempt = await documents.GetListViewItemsByKeyAsync(Admin, parent.Key, null, "name", null, Direction.Ascending, child.Key.ToString(), 0, 1);
                found += attempt.Success && attempt.Result!.Items.Total == 1 ? 1 : 0;
            }

            foreach (var (parent, child) in new[] { (MediaFolder, lastMediaChild), (MonthsMediaFolder, lastReport) })
            {
                var mediaAttempt = await mediaList.GetListViewItemsByKeyAsync(Admin, parent.Key, null, "name", Direction.Ascending, child.Key.ToString(), 0, 1);
                found += mediaAttempt.Success && mediaAttempt.Result!.Items.Total == 1 ? 1 : 0;
            }

            if (found == 4)
            {
                return;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The search index did not catch up with the test content within a minute");
            }

            await Task.Delay(250);
        }
    }

    public async Task DisposeAsync()
    {
        await Site.DisposeAsync();
    }

    private async Task<IDataType> CreateListViewAsync(Guid sourceKey, string name)
    {
        var dataTypes = Services.GetRequiredService<IDataTypeService>();
        var source = await dataTypes.GetAsync(sourceKey) ?? throw new InvalidOperationException("Default list view not found");
        var config = new Dictionary<string, object>(source.ConfigurationData)
        {
            ["pageSize"] = 10,
            ["includeProperties"] = new[]
            {
                Column("name"), Column("updateDate"), Column("createDate"), Column("sortOrder"),
            },
        };

        Services.GetRequiredService<PropertyEditorCollection>().TryGet(UmbConstants.PropertyEditors.Aliases.ListView, out var editor);
        var dataType = new DataType(editor!, Services.GetRequiredService<IConfigurationEditorJsonSerializer>(), UmbConstants.System.Root)
        {
            Name = name,
            DatabaseType = ValueStorageType.Nvarchar,
            ConfigurationData = config,
        };
        Check(await dataTypes.CreateAsync(dataType, SuperUser));
        return dataType;

        static Dictionary<string, object> Column(string alias) => new() { ["alias"] = alias, ["header"] = alias, ["isSystem"] = true };
    }

    private static void Check(dynamic attempt)
    {
        if (!attempt.Success)
        {
            throw new InvalidOperationException($"Test setup failed: {attempt.Status}");
        }
    }
}
