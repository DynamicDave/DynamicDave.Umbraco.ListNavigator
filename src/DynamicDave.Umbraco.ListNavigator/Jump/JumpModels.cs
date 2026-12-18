namespace DynamicDave.Umbraco.ListNavigator.Jump;

public abstract record JumpTarget;

public sealed record LetterTarget(char Letter) : JumpTarget;

public sealed record MonthTarget(int Year, int Month) : JumpTarget;

public sealed record ListProbeItem(string? Name, DateTime? Date);

/// <summary>One item of the list (null when out of range) plus the total number of items.</summary>
public sealed record ProbePage(long Total, ListProbeItem? Item);

public sealed record JumpResult(int PageNumber, int Skip, long Total);
