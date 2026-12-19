using Umbraco.Cms.Core.Search;
using Umbraco.Cms.Core.Search.Querying;
using Umbraco.Cms.Core.Search.Querying.Faceting;
using Umbraco.Cms.Core.Search.Querying.Filtering;
using Umbraco.Cms.Core.Search.Querying.Sorting;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>
/// Hands Umbraco's search service a searcher that records the keys of every match, in the index's order, and gives the
/// service no documents back, so it loads no entities. One instance per read: it holds the keys of that one search.
/// The service still builds the query itself (text, parent, culture, sort), so the keys are those of the list view.
/// </summary>
internal sealed class SearchKeyCapture(ISearcherResolver inner) : ISearcherResolver
{
    // The first request asks for this many; a larger list is asked for again with its total
    private const int FirstTake = 10_000;

    /// <summary>The keys of the last search, in the index's order; null until a search ran.</summary>
    public IReadOnlyList<Guid>? Keys { get; private set; }

    public ISearcher? GetSearcher(string indexAlias)
        => inner.GetSearcher(indexAlias) is { } searcher ? new CapturingSearcher(searcher, this) : null;

    private sealed class CapturingSearcher(ISearcher inner, SearchKeyCapture owner) : ISearcher
    {
        public async Task<SearchResult> SearchAsync(
            string indexAlias,
            string? query,
            IEnumerable<Filter>? filters,
            IEnumerable<Facet>? facets,
            IEnumerable<Sorter>? sorters,
            string? culture,
            string? segment,
            AccessContext? accessContext,
            int skip,
            int take,
            int maxSuggestions,
            CancellationToken cancellationToken)
        {
            var filterList = filters?.ToList();
            var facetList = facets?.ToList();
            var sorterList = sorters?.ToList();

            var result = await inner.SearchAsync(
                indexAlias, query, filterList, facetList, sorterList, culture, segment, accessContext, 0, FirstTake, maxSuggestions, cancellationToken);
            var documents = result.Documents.ToList();
            if (result.Total > documents.Count)
            {
                result = await inner.SearchAsync(
                    indexAlias, query, filterList, facetList, sorterList, culture, segment, accessContext, 0, (int)Math.Min(result.Total, int.MaxValue), maxSuggestions, cancellationToken);
                documents = result.Documents.ToList();
            }

            owner.Keys = documents.Select(d => d.Id).Distinct().ToList();
            return new SearchResult(result.Total, [], result.Facets, result.Suggestions);
        }
    }
}
