using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.ContentEditing;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Infrastructure.Scoping;

namespace TestSite.Seeding;

/// <summary>
/// Seeds the list navigator test data once (guarded by the key-value flag below): a "Catalogue" with 12,000 published
/// products (list view with page size 50), a small "Outlet" catalogue with 300 products, 3,000 media items, 400 members,
/// 60 users and a restricted editor whose start node is "Outlet". Everything runs in a clean execution flow in batches
/// of 500 per scope so SQLite never holds one huge transaction.
/// </summary>
public class TestSiteSeeder(
    IRuntimeState runtimeState,
    IContentService contentService,
    IContentTypeService contentTypeService,
    IMediaService mediaService,
    IMemberService memberService,
    IUserService userService,
    IBackOfficeUserManager userManager,
    IDataTypeService dataTypeService,
    IKeyValueService keyValueService,
    IScopeProvider scopeProvider,
    PropertyEditorCollection propertyEditors,
    IConfigurationEditorJsonSerializer configurationSerializer,
    IShortStringHelper shortStringHelper,
    IConfiguration configuration,
    IWebHostEnvironment hostEnvironment,
    IHostApplicationLifetime lifetime,
    ILogger<TestSiteSeeder> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    private const string Flag = "DynamicDave.ListNavigator.Seeded";
    private const int Batch = 500;
    private const int ProductBatch = 50; // larger scopes slow down and eventually stall publishing on SQLite
    private const int Products = 12_000;
    private const int OutletProducts = 300;
    private const int MediaItems = 3_000;
    private const int Members = 400;
    private const int Users = 60;

    // Umbraco's saves on SQLite stall after a few thousand in one process. The seeder is resumable: it stops the
    // application after this many saves and carries on where it left off when the site starts again.
    private const int SavesPerRun = 1_000;
    private int _saves;

    private static readonly Guid SuperUser = Constants.Security.SuperUserKey;

    private static readonly string[] Adjectives =
    [
        "Amber", "Bright", "Crisp", "Dusty", "Eager", "Frosty", "Golden", "Hollow", "Ivory", "Jolly", "Keen", "Lucky", "Misty",
        "Noble", "Opal", "Plain", "Quiet", "Rustic", "Silver", "Tidy", "Urban", "Velvet", "Wild", "Xenial", "Young", "Zesty",
    ];

    private static readonly string[] Nouns =
    [
        "kettle", "lamp", "chair", "table", "mug", "clock", "vase", "rug", "shelf", "mirror", "basket", "bottle", "blanket", "candle",
        "pillow", "tray", "stool", "jar", "frame", "hook",
    ];

    // Names that do not start with a plain capital, cycled through by index.
    private static readonly string[] Odd =
    [
        "Éclair", "éclair", "Ünder", "ijs", "IJsvogel", "3D-printer", "7 wonders", "\"Quoted\" edition", "'Single' edition", "_underscore", "(bracket)", "Ørsted", "çedilla", "Zebra",
    ];

    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtimeState.Level != RuntimeLevel.Run || keyValueService.GetValue(Flag) is not null)
        {
            return;
        }

        logger.LogInformation("Seeding list navigator test data");

        // A fresh flow without the ambient scope state of the startup flow (avoids SQLite lock waits in user creation).
        Task task;
        using (ExecutionContext.SuppressFlow())
        {
            task = Task.Run(SeedAsync, cancellationToken);
        }

        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Seeding paused after {Saves} saves; the application stops now. Start it again to continue.", SavesPerRun);
            lifetime.StopApplication();
            return;
        }

        keyValueService.SetValue(Flag, "true");
        logger.LogInformation("Seeded list navigator test data");
    }

    private async Task SeedAsync()
    {
        var (product, catalogue) = await CreateContentTypesAsync();

        var outlet = SeedCatalogue("Outlet", catalogue, product, OutletProducts, 0);
        SeedCatalogue("Catalogue", catalogue, product, Products, 100_000);
        SeedMedia();
        SeedMembers();
        await SeedUsersAsync(outlet);
    }

    private async Task<(IContentType Product, IContentType Catalogue)> CreateContentTypesAsync()
    {
        var existing = contentTypeService.Get("product");
        if (existing is not null)
        {
            return (existing, contentTypeService.Get("productCatalogue")!);
        }

        var product = new ContentType(shortStringHelper, Constants.System.Root) { Alias = "product", Name = "Product" };
        LogIfFailed("Create product", await contentTypeService.CreateAsync(product, SuperUser));

        var listView = await CreateListViewDataTypeAsync();
        var catalogue = new ContentType(shortStringHelper, Constants.System.Root)
        {
            Alias = "productCatalogue",
            Name = "Product catalogue",
            AllowedAsRoot = true,
            ListView = listView.Key,
            AllowedContentTypes = [new ContentTypeSort(product.Key, 0, product.Alias)],
        };
        LogIfFailed("Create catalogue", await contentTypeService.CreateAsync(catalogue, SuperUser));
        return (product, catalogue);
    }

    private async Task<IDataType> CreateListViewDataTypeAsync()
    {
        var source = await dataTypeService.GetAsync(Constants.DataTypes.Guids.ListViewContentGuid)
            ?? throw new InvalidOperationException("Default content list view data type not found");
        var config = new Dictionary<string, object>(source.ConfigurationData)
        {
            ["pageSize"] = 50,
            ["includeProperties"] = new[]
            {
                Column("name", "Name"),
                Column("updateDate", "Last edited"),
                Column("createDate", "Created"),
                Column("sortOrder", "Sort order"),
            },
        };

        propertyEditors.TryGet(Constants.PropertyEditors.Aliases.ListView, out var editor);
        var dataType = new DataType(editor!, configurationSerializer, Constants.System.Root)
        {
            Name = "Products list view",
            DatabaseType = ValueStorageType.Nvarchar,
            ConfigurationData = config,
        };
        LogIfFailed("Create list view data type", await dataTypeService.CreateAsync(dataType, SuperUser));
        return dataType;

        static Dictionary<string, object> Column(string alias, string header)
            => new() { ["alias"] = alias, ["header"] = header, ["isSystem"] = 1 };
    }

    private static string ProductName(int i)
    {
        var name = i % 41 == 0
            ? $"{Odd[(i / 41) % Odd.Length]} {Nouns[i % Nouns.Length]} {i}"
            : $"{Adjectives[i % Adjectives.Length]} {Nouns[(i / Adjectives.Length) % Nouns.Length]} {i}";
        return i % 13 == 0 ? name.ToLowerInvariant() : name;
    }

    private IContent SeedCatalogue(string name, IContentType catalogueType, IContentType productType, int count, int nameOffset)
    {
        var catalogue = contentService.GetRootContent().FirstOrDefault(c => c.Name == name);
        if (catalogue is null)
        {
            catalogue = contentService.Create(name, Constants.System.Root, catalogueType);
            contentService.Save(catalogue);
            Publish(catalogue);
        }

        var done = (int)contentService.CountChildren(catalogue.Id);

        var random = new Random(name.Length * 7919);
        var start = new DateTime(2019, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var rangeSeconds = (int)(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) - start).TotalSeconds;

        for (var from = done; from < count; from += ProductBatch)
        {
            for (var i = from; i < Math.Min(from + ProductBatch, count); i++)
            {
                Budget();
                var product = contentService.Create(ProductName(nameOffset + i), catalogue, productType.Alias);
                product.CreateDate = start.AddSeconds(random.Next(rangeSeconds));
                contentService.Save(product);
                Publish(product);
            }

            if ((Math.Min(from + ProductBatch, count)) % 500 == 0) logger.LogInformation("{Name}: {Done} of {Count} products", name, Math.Min(from + Batch, count), count);
        }

        // A run that was cut short can leave its last product saved but not published.
        for (var page = 0; ; page++)
        {
            var children = contentService.GetPagedChildren(catalogue.Id, page, 500, out var total, propertyAliases: null, filter: null, ordering: null, loadTemplates: true).ToList();
            foreach (var child in children.Where(c => !c.Published))
            {
                Publish(child);
            }

            if ((page + 1) * 500L >= total)
            {
                break;
            }
        }

        return catalogue;
    }

    private void SeedMedia()
    {
        var folderPath = Path.Combine(hostEnvironment.WebRootPath, "media", "listnavigator");
        Directory.CreateDirectory(folderPath);
        // 1x1 transparent PNG
        System.IO.File.WriteAllBytes(
            Path.Combine(folderPath, "pixel.png"),
            Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNgYGD4DwABBAEAwS2OUAAAAABJRU5ErkJggg=="));

        var folder = mediaService.GetRootMedia().FirstOrDefault(m => m.Name == "Product photos");
        if (folder is null)
        {
            folder = mediaService.CreateMedia("Product photos", Constants.System.Root, Constants.Conventions.MediaTypes.Folder);
            mediaService.Save(folder);
        }

        var doneMedia = mediaService.CountChildren(folder.Id);

        const string src = "{\"src\":\"/media/listnavigator/pixel.png\"}";
        for (var from = doneMedia; from < MediaItems; from += Batch)
        {
            using var scope = scopeProvider.CreateScope();
            for (var i = from; i < Math.Min(from + Batch, MediaItems); i++)
            {
                Budget();
                var media = mediaService.CreateMedia(ProductName(i + 5_000).Replace('"', ' ') + " photo", folder, Constants.Conventions.MediaTypes.Image);
                media.SetValue("umbracoFile", src);
                media.SetValue("umbracoWidth", 1);
                media.SetValue("umbracoHeight", 1);
                media.SetValue("umbracoBytes", 70);
                media.SetValue("umbracoExtension", "png");
                mediaService.Save(media);
            }

            scope.Complete();
            logger.LogInformation("Media: {Done} of {Count}", Math.Min(from + Batch, MediaItems), MediaItems);
        }
    }

    private void SeedMembers()
    {
        if (memberService.GetAllMembers().Take(1).Any())
        {
            return;
        }

        for (var from = 0; from < Members; from += Batch)
        {
            using var scope = scopeProvider.CreateScope();
            for (var i = from; i < Math.Min(from + Batch, Members); i++)
            {
                var name = $"{Adjectives[i % Adjectives.Length]} Member {i + 1}";
                var email = $"member{i + 1:000}@listnavigator.test";
                memberService.CreateMemberWithIdentity(email, email, name, "Member");
            }

            scope.Complete();
        }

        logger.LogInformation("Members: {Count}", Members);
    }

    private async Task SeedUsersAsync(IContent outlet)
    {
        if (userService.GetByEmail("restricted@listnavigator.test") is not null)
        {
            return;
        }

        for (var i = 1; i <= Users; i++)
        {
            var email = $"user{i:00}@listnavigator.test";
            var created = await userService.CreateAsync(
                SuperUser,
                new UserCreateModel
                {
                    Email = email,
                    UserName = email,
                    Name = $"{Adjectives[i % Adjectives.Length]} User {i}",
                    UserGroupKeys = new HashSet<Guid> { Constants.Security.EditorGroupKey },
                },
                approveUser: true);
            LogIfFailed($"Create user {email}", created);
        }

        await CreateRestrictedEditorAsync(outlet);
    }

    private async Task CreateRestrictedEditorAsync(IContent outlet)
    {
        const string email = "restricted@listnavigator.test";
        var password = configuration["TestSite:RestrictedPassword"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("TestSite:RestrictedPassword is not configured; skipping the restricted editor");
            return;
        }

        var created = await userService.CreateAsync(
            SuperUser,
            new UserCreateModel
            {
                Email = email,
                UserName = email,
                Name = "Restricted Editor",
                UserGroupKeys = new HashSet<Guid> { Constants.Security.EditorGroupKey },
            },
            approveUser: true);
        if (!created.Success)
        {
            logger.LogWarning("Create restricted editor failed: {Status}", created.Status);
            return;
        }

        var identityUser = await userManager.FindByEmailAsync(email);
        if (identityUser is null)
        {
            logger.LogWarning("Restricted editor not found after creation");
            return;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(identityUser);
        var passwordResult = await userManager.ResetPasswordAsync(identityUser, token, password);
        if (!passwordResult.Succeeded)
        {
            logger.LogWarning("Setting the restricted editor password failed: {Errors}", string.Join(", ", passwordResult.Errors.Select(e => e.Code)));
        }

        var update = await userService.UpdateAsync(
            SuperUser,
            new UserUpdateModel
            {
                ExistingUserKey = created.Result.CreatedUser!.Key,
                Email = email,
                UserName = email,
                Name = "Restricted Editor",
                LanguageIsoCode = "en-US",
                UserGroupKeys = new HashSet<Guid> { Constants.Security.EditorGroupKey },
                ContentStartNodeKeys = new HashSet<Guid> { outlet.Key },
                HasContentRootAccess = false,
                MediaStartNodeKeys = new HashSet<Guid>(),
                HasMediaRootAccess = true,
            });
        LogIfFailed("Restrict editor start node", update);
    }

    private void Budget()
    {
        if (++_saves > SavesPerRun)
        {
            throw new OperationCanceledException();
        }
    }

    private void Publish(IContent content)
    {
        var result = contentService.Publish(content, ["*"]);
        if (!result.Success)
        {
            logger.LogWarning("Publishing {Name} failed: {Result}", content.Name, result.Result);
        }
    }

    private void LogIfFailed(string action, dynamic attempt)
    {
        if (!attempt.Success)
        {
            logger.LogWarning("{Action} failed: {Status}", action, (object?)attempt.Status);
        }
    }
}
