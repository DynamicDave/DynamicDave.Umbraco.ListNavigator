using DynamicDave.Umbraco.ListNavigator.Jump;

namespace DynamicDave.Umbraco.ListNavigator.Tests.Fakes;

/// <summary>In-memory list that counts how often it is read.</summary>
internal sealed class FakeListProbe : IListProbe
{
    private readonly IReadOnlyList<ListProbeItem> _items;

    public FakeListProbe(IReadOnlyList<ListProbeItem> items) => _items = items;

    public int Reads { get; private set; }

    public static FakeListProbe FromNames(params (string Name, int Count)[] groups)
    {
        var items = new List<ListProbeItem>();
        foreach (var (name, count) in groups)
        {
            for (var i = 0; i < count; i++)
            {
                items.Add(new ListProbeItem(name + i, null));
            }
        }

        return new FakeListProbe(items);
    }

    public static FakeListProbe FromDates(params (DateTime Date, int Count)[] groups)
    {
        var items = new List<ListProbeItem>();
        foreach (var (date, count) in groups)
        {
            for (var i = 0; i < count; i++)
            {
                items.Add(new ListProbeItem(null, date.AddHours(i)));
            }
        }

        return new FakeListProbe(items);
    }

    public Task<ProbePage> ReadAsync(int skip, CancellationToken ct)
    {
        Reads++;
        var item = skip >= 0 && skip < _items.Count ? _items[skip] : null;
        return Task.FromResult(new ProbePage(_items.Count, item));
    }
}
