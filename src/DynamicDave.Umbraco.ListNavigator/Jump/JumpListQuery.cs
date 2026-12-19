using NPoco;
using Umbraco.Cms.Core;
using UmbConstants = Umbraco.Cms.Core.Constants;
using Umbraco.Cms.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Search;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Persistence;
using Umbraco.Cms.Infrastructure.Persistence.SqlSyntax;
using Umbraco.Cms.Infrastructure.Scoping;
using Umbraco.Extensions;
using Tables = Umbraco.Cms.Core.Constants.DatabaseSchema.Tables;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>
/// Reads a list's children in the order Umbraco's list view shows them, reading only what a jump needs.
/// <para>
/// Without a filter it reads Umbraco's tables directly and mirrors <c>DocumentRepository</c>/<c>MediaRepository.GetPage</c>
/// (17.0–19.0): the children of the parent with their current version; the name ordered on <c>umbracoNode.text</c>, or
/// for a culture on <c>COALESCE(culture name, text)</c>; the update date on <c>umbracoContentVersion.versionDate</c>; the
/// create date on <c>umbracoNode.createDate</c>; ties always on the node id ascending (also in a descending list).
/// Umbraco's own paged query is not used: a jump would need ~17 of them, and each one's ORDER BY over the
/// published-version join takes about half a second on a list of 100,000.
/// </para>
/// <para>
/// With a filter, Umbraco 19 no longer filters in SQL: <c>ContentSearchServiceBase</c> runs the editor's text as a
/// full-text query against the search index (words and word prefixes, not a substring; a stop word such as "an" finds
/// nothing; a GUID is a key filter) and sorts in the index (a date sort is not applied: the list then comes in the
/// index's default order). That cannot be mirrored in SQL, so a filtered list is read through Umbraco's own
/// <see cref="IContentSearchService"/> / <see cref="IMediaSearchService"/>, which is what the list view service calls.
/// To keep that fast on a large list, the service gets a searcher that only records the keys of the matches
/// (<see cref="SearchKeyCapture"/>), so it loads no entities; the names and dates of those keys come from one query on
/// the parent's children. When a site has replaced Umbraco's search service, the list is read through that service,
/// entity by entity.
/// </para>
/// </summary>
public sealed class JumpListQuery(
    IScopeProvider scopeProvider,
    IContentSearchService contentSearchService,
    IMediaSearchService mediaSearchService,
    IIdKeyMap idKeyMap,
    ISearcherResolver searcherResolver,
    IServiceProvider serviceProvider,
    ILogger<JumpListQuery> logger)
{
    // Items per call to the search service when a filtered list is read
    private const int SearchPageSize = 500;

    /// <summary>Every child of the list in list order, with the value it is sorted on.</summary>
    public async Task<IReadOnlyList<JumpListRow>> ReadAsync(JumpList list, CancellationToken ct)
    {
        var field = list.Field ?? throw new ArgumentException("The list has no jump field.", nameof(list));
        if (IsFiltered(list))
        {
            return await ReadFilteredAsync(list, field, ct);
        }

        using var scope = scopeProvider.CreateScope(autoComplete: true);
        var parts = new QueryParts(scope.SqlContext, list);

        var value = field == JumpField.Name ? parts.NameColumn : parts.DateColumn(field);
        var valueAlias = field == JumpField.Name ? "SortName" : "SortDate";
        var sql = scope.SqlContext.Sql($"SELECT {parts.NodeId} AS NodeId, {value} AS {valueAlias}");
        parts.AppendFromAndWhere(sql);
        sql.Append($"ORDER BY {value} {Dir(list.Direction)}, {parts.NodeId} ASC");

        var rows = await scope.Database.FetchAsync<RowDto>(sql, ct);
        return rows.Select(r => new JumpListRow(r.NodeId, r.SortName, AsUtc(r.SortDate))).ToList();
    }

    /// <summary>The number of children and how many of them sort before the target month in the list's direction.</summary>
    public async Task<(long Total, long Before)> CountMonthAsync(JumpList list, MonthTarget month, CancellationToken ct)
    {
        var date = DateColumnOf(list);
        var start = new DateTime(month.Year, month.Month, 1);
        ThrowIfFiltered(list);
        using var scope = scopeProvider.CreateScope(autoComplete: true);
        var parts = new QueryParts(scope.SqlContext, list);

        // Ascending: everything older than the month. Descending: everything newer than the month.
        var before = list.Direction == Direction.Descending
            ? $"CASE WHEN {parts.DateColumn(date)} >= @0 THEN 1 ELSE 0 END"
            : $"CASE WHEN {parts.DateColumn(date)} < @0 THEN 1 ELSE 0 END";
        var sql = scope.SqlContext.Sql(
            $"SELECT COUNT(*) AS Total, SUM({before}) AS BeforeCount",
            list.Direction == Direction.Descending ? start.AddMonths(1) : start);
        parts.AppendFromAndWhere(sql);

        var counts = (await scope.Database.FetchAsync<CountDto>(sql, ct)).Single();
        return (counts.Total, counts.BeforeCount ?? 0);
    }

    /// <summary>The oldest and newest value of the list's date (null for an empty list).</summary>
    public async Task<(DateTime? Min, DateTime? Max)> DateRangeAsync(JumpList list, CancellationToken ct)
    {
        var date = DateColumnOf(list);
        ThrowIfFiltered(list);
        using var scope = scopeProvider.CreateScope(autoComplete: true);
        var parts = new QueryParts(scope.SqlContext, list);
        var sql = scope.SqlContext.Sql($"SELECT MIN({parts.DateColumn(date)}) AS MinDate, MAX({parts.DateColumn(date)}) AS MaxDate");
        parts.AppendFromAndWhere(sql);

        var range = (await scope.Database.FetchAsync<RangeDto>(sql, ct)).Single();
        return (AsUtc(range.MinDate), AsUtc(range.MaxDate));
    }

    /// <summary>
    /// Whether the list has a filter, so it comes from the search index in the index's order: only <see cref="ReadAsync"/>
    /// reads it, the counting queries do not apply.
    /// </summary>
    public static bool IsFiltered(JumpList list) => !string.IsNullOrWhiteSpace(list.Filter);

    private static void ThrowIfFiltered(JumpList list)
    {
        if (IsFiltered(list))
        {
            throw new ArgumentException("A filtered list is read with ReadAsync.", nameof(list));
        }
    }

    /// <summary>The filtered list as Umbraco's search service returns it to the list view.</summary>
    private async Task<IReadOnlyList<JumpListRow>> ReadFilteredAsync(JumpList list, JumpField field, CancellationToken ct)
    {
        var isDocument = list.ObjectType == UmbConstants.ObjectTypes.Document;
        Guid? parentKey = null;
        if (list.ParentId != UmbConstants.System.Root)
        {
            var key = idKeyMap.GetKeyForId(list.ParentId, isDocument ? UmbracoObjectTypes.Document : UmbracoObjectTypes.Media);
            if (!key.Success)
            {
                return [];
            }

            parentKey = key.Result;
        }

        // As the list view service orders: the system field, the culture for a document's name
        var ordering = Ordering.By(FieldAlias(field), list.Direction, isDocument ? list.Culture : null);
        IReadOnlyList<Guid>? keys;
        try
        {
            keys = await SearchKeysAsync(list, isDocument, parentKey, ordering);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Umbraco changed how its search service is built or searches: read through the registered service instead
            logger.LogWarning(e, "List Navigator could not read the filtered list's keys from the search index; reading it through the search service");
            keys = null;
        }

        if (keys is not null)
        {
            var children = await ReadChildrenByKeyAsync(list, field, ct);
            var found = new List<JumpListRow>(keys.Count);
            foreach (var key in keys)
            {
                if (children.TryGetValue(key, out var row))
                {
                    found.Add(row);
                }
            }

            return found;
        }

        return await ReadThroughServiceAsync(list, field, isDocument, parentKey, ordering, ct);
    }

    /// <summary>
    /// The keys of the filtered list in the list view's order, from Umbraco's own search service with a searcher that
    /// records them (<see cref="SearchKeyCapture"/>); null when the site uses another search service or the service did
    /// not search the index.
    /// </summary>
    private async Task<IReadOnlyList<Guid>?> SearchKeysAsync(JumpList list, bool isDocument, Guid? parentKey, Ordering ordering)
    {
        var capture = new SearchKeyCapture(searcherResolver);
        if (isDocument)
        {
            if (contentSearchService.GetType() != typeof(ContentSearchService))
            {
                return null;
            }

            await ActivatorUtilities.CreateInstance<ContentSearchService>(serviceProvider, capture)
                .SearchChildrenAsync(list.Filter!, parentKey, [], ordering, false, 0, 1);
        }
        else
        {
            if (mediaSearchService.GetType() != typeof(MediaSearchService))
            {
                return null;
            }

            await ActivatorUtilities.CreateInstance<MediaSearchService>(serviceProvider, capture)
                .SearchChildrenAsync(list.Filter!, parentKey, [], ordering, false, 0, 1);
        }

        return capture.Keys;
    }

    /// <summary>Every child of the list by key, with the value the list is sorted on (no filter, no order).</summary>
    private async Task<Dictionary<Guid, JumpListRow>> ReadChildrenByKeyAsync(JumpList list, JumpField field, CancellationToken ct)
    {
        using var scope = scopeProvider.CreateScope(autoComplete: true);
        var parts = new QueryParts(scope.SqlContext, list);
        var value = field == JumpField.Name ? parts.NameColumn : parts.DateColumn(field);
        var valueAlias = field == JumpField.Name ? "SortName" : "SortDate";
        var sql = scope.SqlContext.Sql($"SELECT {parts.NodeId} AS NodeId, {parts.NodeKey} AS NodeKey, {value} AS {valueAlias}");
        parts.AppendFromAndWhere(sql);

        var rows = await scope.Database.FetchAsync<RowDto>(sql, ct);
        var byKey = new Dictionary<Guid, JumpListRow>(rows.Count);
        foreach (var r in rows)
        {
            byKey[r.NodeKey] = new JumpListRow(r.NodeId, r.SortName, AsUtc(r.SortDate));
        }

        return byKey;
    }

    /// <summary>The filtered list as a replaced search service returns it to the list view, page by page.</summary>
    private async Task<IReadOnlyList<JumpListRow>> ReadThroughServiceAsync(
        JumpList list, JumpField field, bool isDocument, Guid? parentKey, Ordering ordering, CancellationToken ct)
    {
        var rows = new List<JumpListRow>();
        while (true)
        {
            ct.ThrowIfCancellationRequested();

            // No custom properties and no templates: only the name and the system dates are read
            var page = isDocument
                ? Page(await contentSearchService.SearchChildrenAsync(list.Filter!, parentKey, [], ordering, false, rows.Count, SearchPageSize))
                : Page(await mediaSearchService.SearchChildrenAsync(list.Filter!, parentKey, [], ordering, false, rows.Count, SearchPageSize));

            var before = rows.Count;
            rows.AddRange(page.Items.Select(item => Row(item, field, list.Culture)));
            if (rows.Count >= page.Total || rows.Count == before)
            {
                return rows;
            }
        }
    }

    private static (IEnumerable<IContentBase> Items, long Total) Page<T>(PagedModel<T> page)
        where T : IContentBase
        => (page.Items.Cast<IContentBase>(), page.Total);

    private static JumpListRow Row(IContentBase item, JumpField field, string? culture) => field switch
    {
        JumpField.Name => new JumpListRow(
            item.Id,
            culture is not null && item is IContent content ? content.GetCultureName(culture) ?? content.Name : item.Name,
            null),
        JumpField.CreateDate => new JumpListRow(item.Id, null, AsUtc(item.CreateDate)),
        _ => new JumpListRow(item.Id, null, AsUtc(item.UpdateDate)),
    };

    private static string FieldAlias(JumpField field) => field switch
    {
        JumpField.Name => "name",
        JumpField.CreateDate => "createDate",
        _ => "updateDate",
    };

    // Umbraco stores system dates in UTC and its entities say so (Kind Utc). Its SQL Server mapper already returns
    // Utc; on SQLite a raw read is Unspecified, which would drop the "Z" from the dates in the JSON response.
    private static DateTime? AsUtc(DateTime? date)
        => date is { Kind: DateTimeKind.Unspecified } value ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : date;

    private static JumpField DateColumnOf(JumpList list)
        => list.Field is JumpField.CreateDate or JumpField.UpdateDate
            ? list.Field.Value
            : throw new ArgumentException("The list is not sorted on a date.", nameof(list));

    private static string Dir(Direction direction) => direction == Direction.Descending ? "DESC" : "ASC";

    private sealed class QueryParts
    {
        private readonly ISqlSyntaxProvider _syntax;
        private readonly JumpList _list;
        private readonly string _node;
        private readonly string _version;
        private readonly string _variant;

        public QueryParts(ISqlContext sqlContext, JumpList list)
        {
            _syntax = sqlContext.SqlSyntax;
            _list = list;

            _node = _syntax.GetQuotedTableName(Tables.Node);
            _version = _syntax.GetQuotedTableName(Tables.ContentVersion);
            _variant = _syntax.GetQuotedTableName("ccv");

            NodeId = Column(_node, "id");
            NodeKey = Column(_node, "uniqueId");
            InvariantName = Column(_node, "text");
            NameColumn = HasCulture ? $"COALESCE({Column(_variant, "name")}, {InvariantName})" : InvariantName;
        }

        public string NodeId { get; }

        public string NodeKey { get; }

        public string NameColumn { get; }

        private string InvariantName { get; }

        private bool HasCulture => _list.Culture is not null && _list.ObjectType == UmbConstants.ObjectTypes.Document;

        public string DateColumn(JumpField field) => field switch
        {
            JumpField.CreateDate => Column(_node, "createDate"),
            JumpField.UpdateDate => Column(_version, "versionDate"),
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };

        public void AppendFromAndWhere(Sql<ISqlContext> sql)
        {
            sql.Append($"FROM {_node}");
            sql.Append(
                $"INNER JOIN {_version} ON {Column(_version, "nodeId")} = {NodeId} AND {Column(_version, "current")} = 1");

            if (HasCulture)
            {
                var language = _syntax.GetQuotedTableName(Tables.Language);
                sql.Append(
                    $"LEFT JOIN {_syntax.GetQuotedTableName(Tables.ContentVersionCultureVariation)} {_variant}"
                    + $" ON {Column(_variant, "versionId")} = {Column(_version, "id")}"
                    + $" AND {Column(_variant, "languageId")} = (SELECT {Column(language, "id")} FROM {language} WHERE {Column(language, "languageISOCode")} = @0)",
                    _list.Culture!);
            }

            sql.Append(
                $"WHERE {Column(_node, "parentId")} = @0 AND {Column(_node, "nodeObjectType")} = @1",
                _list.ParentId,
                _list.ObjectType);

        }

        private string Column(string quotedTable, string column) => $"{quotedTable}.{_syntax.GetQuotedColumnName(column)}";
    }

    private sealed class RowDto
    {
        public int NodeId { get; set; }

        public Guid NodeKey { get; set; }

        public string? SortName { get; set; }

        public DateTime? SortDate { get; set; }
    }

    private sealed class CountDto
    {
        public long Total { get; set; }

        public long? BeforeCount { get; set; }
    }

    private sealed class RangeDto
    {
        public DateTime? MinDate { get; set; }

        public DateTime? MaxDate { get; set; }
    }
}
