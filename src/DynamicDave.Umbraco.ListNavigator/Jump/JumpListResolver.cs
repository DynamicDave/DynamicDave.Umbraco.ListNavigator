using Umbraco.Cms.Core;
using UmbConstants = Umbraco.Cms.Core.Constants;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;
using Umbraco.Extensions;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>
/// Turns a jump request into the list it runs in, with the checks of Umbraco's list view services
/// (<c>ContentListViewServiceBase</c>, the same in 17.0–19.0): the parent must exist, the list view comes from the
/// parent's type or from <c>dataTypeId</c>, and <c>orderBy</c> must be <c>name</c> or one of the list view's columns.
/// A refused request gets the name of the <see cref="ContentCollectionOperationStatus"/> Umbraco would answer with,
/// so the error codes of the API stay those of the list service.
/// </summary>
public sealed class JumpListResolver(
    IContentService contentService,
    IMediaService mediaService,
    IContentTypeService contentTypeService,
    IMediaTypeService mediaTypeService,
    IDataTypeService dataTypeService)
{
    // Both GetById(Guid) members moved to a base interface in Umbraco 18, so a direct call compiled against 17 fails there
    private static readonly Func<IContentService, Guid, IContent?> GetContent =
        InterfaceMethod.Bind<IContentService, Guid, IContent?>(nameof(IContentService.GetById));

    private static readonly Func<IMediaService, Guid, IMedia?> GetMedia =
        InterfaceMethod.Bind<IMediaService, Guid, IMedia?>(nameof(IMediaService.GetById));

    public async Task<JumpListResolution> ResolveDocumentAsync(
        Guid parentKey, Guid? dataTypeKey, string orderBy, string? culture, Direction direction, string? filter)
    {
        var parent = GetContent(contentService, parentKey);
        if (parent is null)
        {
            return Refuse(ContentCollectionOperationStatus.ContentNotFound);
        }

        var contentType = await contentTypeService.GetAsync(parent.ContentType.Key);
        if (contentType is null)
        {
            return Refuse(ContentCollectionOperationStatus.ContentTypeNotFound);
        }

        return await ResolveAsync(
            UmbConstants.ObjectTypes.Document, parent.Id, contentType, dataTypeKey, UmbConstants.DataTypes.Guids.ListViewContentGuid, orderBy, culture, direction, filter);
    }

    public async Task<JumpListResolution> ResolveMediaAsync(
        Guid? parentKey, Guid? dataTypeKey, string orderBy, Direction direction, string? filter)
    {
        var parentId = UmbConstants.System.Root;
        IMediaType? mediaType = null;
        if (parentKey is { } key)
        {
            var parent = GetMedia(mediaService, key);
            if (parent is null)
            {
                return Refuse(ContentCollectionOperationStatus.ContentNotFound);
            }

            parentId = parent.Id;
            mediaType = await mediaTypeService.GetAsync(parent.ContentType.Key);
            if (mediaType is null)
            {
                return Refuse(ContentCollectionOperationStatus.ContentTypeNotFound);
            }
        }
        else if (dataTypeKey.HasValue)
        {
            // The media root has no type to hold a list view property
            return Refuse(ContentCollectionOperationStatus.DataTypeWithoutContentType);
        }

        // Umbraco's media list view never orders by culture
        return await ResolveAsync(
            UmbConstants.ObjectTypes.Media, parentId, mediaType, dataTypeKey, UmbConstants.DataTypes.Guids.ListViewMediaGuid, orderBy, null, direction, filter);
    }

    private async Task<JumpListResolution> ResolveAsync(
        Guid objectType,
        int parentId,
        IContentTypeComposition? contentType,
        Guid? dataTypeKey,
        Guid defaultListView,
        string orderBy,
        string? culture,
        Direction direction,
        string? filter)
    {
        ListViewConfiguration configuration;
        if (dataTypeKey is { } dataTypeId && contentType is not null)
        {
            var dataType = await dataTypeService.GetAsync(dataTypeId);
            if (dataType is null)
            {
                return Refuse(ContentCollectionOperationStatus.DataTypeNotFound);
            }

            if (dataType.ConfigurationObject is not ListViewConfiguration fromProperty)
            {
                return Refuse(ContentCollectionOperationStatus.DataTypeNotCollection);
            }

            if (!contentType.CompositionPropertyTypes.Any(p => p.DataTypeKey == dataTypeId))
            {
                return Refuse(ContentCollectionOperationStatus.DataTypeNotContentProperty);
            }

            configuration = fromProperty;
        }
        else
        {
            if (contentType is not null && contentType.ListView is null)
            {
                return Refuse(ContentCollectionOperationStatus.ContentNotCollection);
            }

            var dataType = await dataTypeService.GetAsync(contentType?.ListView ?? defaultListView);
            if (dataType?.ConfigurationObject is not ListViewConfiguration fromType)
            {
                return Refuse(ContentCollectionOperationStatus.CollectionNotFound);
            }

            configuration = fromType;
        }

        var columns = configuration.IncludeProperties;
        if (columns is null || columns.Length == 0)
        {
            return Refuse(ContentCollectionOperationStatus.MissingPropertiesInCollectionConfiguration);
        }

        // Umbraco matches column aliases case-sensitively and "name" in any case
        if (!columns.Any(c => c.Alias == orderBy) && !orderBy.InvariantEquals("name"))
        {
            return Refuse(ContentCollectionOperationStatus.OrderByNotPartOfCollectionConfiguration);
        }

        var customField = columns.Any(c => c.Alias == orderBy && c.IsSystem is false);
        var field = customField ? null : FieldOf(orderBy);
        return new JumpListResolution(
            new JumpList(objectType, parentId, field, direction, string.IsNullOrWhiteSpace(culture) ? null : culture, filter),
            null);
    }

    // The system orderings of ContentRepositoryBase.ApplySystemOrdering the jump bar can jump in (compared invariantly there too)
    private static JumpField? FieldOf(string orderBy)
    {
        if (orderBy.InvariantEquals("name"))
        {
            return JumpField.Name;
        }

        if (orderBy.InvariantEquals("createDate"))
        {
            return JumpField.CreateDate;
        }

        if (orderBy.InvariantEquals("updateDate") || orderBy.InvariantEquals("versionDate"))
        {
            return JumpField.UpdateDate;
        }

        return null;
    }

    private static JumpListResolution Refuse(ContentCollectionOperationStatus status) => new(null, status.ToString());
}
