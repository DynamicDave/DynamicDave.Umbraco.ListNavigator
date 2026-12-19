using NPoco;
using Umbraco.Cms.Core;
using UmbConstants = Umbraco.Cms.Core.Constants;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Infrastructure.Persistence;
using Umbraco.Cms.Infrastructure.Persistence.SqlSyntax;
using Umbraco.Cms.Infrastructure.Scoping;
using Umbraco.Extensions;
using Tables = Umbraco.Cms.Core.Constants.DatabaseSchema.Tables;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>
/// Reads a list's children straight from Umbraco's tables, in the order Umbraco's list view shows them, reading only
/// what a jump needs. It mirrors <c>DocumentRepository</c>/<c>MediaRepository.GetPage</c> (17.0–19.0): the children of
/// the parent with their current version; the name ordered on <c>umbracoNode.text</c>, or for a culture on
/// <c>COALESCE(culture name, text)</c>; the update date on <c>umbracoContentVersion.versionDate</c>; the create date on
/// <c>umbracoNode.createDate</c>; ties always on the node id ascending (also in a descending list). The editor's filter
/// is the expression of <c>ContentSearchServiceBase.ParseQuery</c>, with the name swapped for the culture name as in
/// <c>DocumentRepository.GetPage</c>. Umbraco's own paged query is not used: a jump would need ~17 of them, and each
/// one's ORDER BY over the published-version join takes about half a second on a list of 100,000.
/// </summary>
public sealed class JumpListQuery(IScopeProvider scopeProvider)
{
    /// <summary>Every child of the list in list order, with the value it is sorted on.</summary>
    public async Task<IReadOnlyList<JumpListRow>> ReadAsync(JumpList list, CancellationToken ct)
    {
        var field = list.Field ?? throw new ArgumentException("The list has no jump field.", nameof(list));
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
        using var scope = scopeProvider.CreateScope(autoComplete: true);
        var parts = new QueryParts(scope.SqlContext, list);
        var sql = scope.SqlContext.Sql($"SELECT MIN({parts.DateColumn(date)}) AS MinDate, MAX({parts.DateColumn(date)}) AS MaxDate");
        parts.AppendFromAndWhere(sql);

        var range = (await scope.Database.FetchAsync<RangeDto>(sql, ct)).Single();
        return (AsUtc(range.MinDate), AsUtc(range.MaxDate));
    }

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
        private readonly ISqlContext _sqlContext;
        private readonly ISqlSyntaxProvider _syntax;
        private readonly JumpList _list;
        private readonly string _node;
        private readonly string _version;
        private readonly string _variant;

        public QueryParts(ISqlContext sqlContext, JumpList list)
        {
            _sqlContext = sqlContext;
            _syntax = sqlContext.SqlSyntax;
            _list = list;

            // Real table names, not aliases: the filter clauses Umbraco's query builder writes refer to them
            _node = _syntax.GetQuotedTableName(Tables.Node);
            _version = _syntax.GetQuotedTableName(Tables.ContentVersion);
            _variant = _syntax.GetQuotedTableName("ccv");

            NodeId = Column(_node, "id");
            InvariantName = Column(_node, "text");
            NameColumn = HasCulture ? $"COALESCE({Column(_variant, "name")}, {InvariantName})" : InvariantName;
        }

        public string NodeId { get; }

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

            AppendFilter(sql);
        }

        private void AppendFilter(Sql<ISqlContext> sql)
        {
            var filter = _list.Filter;
            if (string.IsNullOrWhiteSpace(filter))
            {
                return;
            }

            // The same expression as ContentSearchServiceBase.ParseQuery, so the SQL (LIKE, case handling) is Umbraco's own
            Guid.TryParse(filter, out var filterAsGuid);
            IEnumerable<Tuple<string, object[]>> clauses;
            string nameField;
            if (_list.ObjectType == UmbConstants.ObjectTypes.Document)
            {
                clauses = _sqlContext.Query<IContent>()
                    .Where(c => (c.Name != null && c.Name.Contains(filter)) || c.Key == filterAsGuid)
                    .GetWhereClauses();
                nameField = _sqlContext.VisitModelField<IContent>(x => x.Name);
            }
            else
            {
                clauses = _sqlContext.Query<IMedia>()
                    .Where(c => (c.Name != null && c.Name.Contains(filter)) || c.Key == filterAsGuid)
                    .GetWhereClauses();
                nameField = _sqlContext.VisitModelField<IMedia>(x => x.Name);
            }

            foreach (var (clause, args) in clauses)
            {
                // DocumentRepository.GetPage searches the culture name; without a culture its join finds none and
                // COALESCE falls back to the node text. MediaRepository searches the node text.
                sql.Append($"AND ({clause.Replace(nameField, NameColumn)})", args);
            }
        }

        private string Column(string quotedTable, string column) => $"{quotedTable}.{_syntax.GetQuotedColumnName(column)}";
    }

    private sealed class RowDto
    {
        public int NodeId { get; set; }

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
