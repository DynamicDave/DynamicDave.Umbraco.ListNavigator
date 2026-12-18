namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>Reads the single item at a position of an already sorted and filtered list.</summary>
public interface IListProbe
{
    Task<ProbePage> ReadAsync(int skip, CancellationToken ct);
}
