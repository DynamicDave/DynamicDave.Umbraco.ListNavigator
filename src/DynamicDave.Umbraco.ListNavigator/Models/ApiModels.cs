using DynamicDave.Umbraco.ListNavigator.Jump;

namespace DynamicDave.Umbraco.ListNavigator.Models;

public class ErrorResponse
{
    public string Error { get; set; } = "";
}

public class SettingsResponse
{
    public bool Content { get; set; }

    public bool Media { get; set; }

    public bool Members { get; set; }

    public bool Users { get; set; }

    public bool Other { get; set; }

    public static SettingsResponse From(ListNavigatorOptions o) => new()
    {
        Content = o.Content,
        Media = o.Media,
        Members = o.Members,
        Users = o.Users,
        Other = o.Other,
    };
}

public class JumpResponse
{
    public int PageNumber { get; set; }

    public int Skip { get; set; }

    public long Total { get; set; }
}

/// <summary>The dates of the first and last item of a list in the requested order (null for an empty list or items without a date).</summary>
public class BoundsResponse
{
    public DateTime? First { get; set; }

    public DateTime? Last { get; set; }
}

/// <summary>Validates the query of a jump request and turns it into a search target.</summary>
public static class JumpRequest
{
    public const int MinYear = 1;

    // DateTime.MaxValue is in year 9999; the search adds a month to the target month, so 9999 could overflow.
    public const int MaxYear = 9998;

    public const int MaxPageSize = 1000;

    /// <summary>Returns the target, or null with the error code in <paramref name="error"/>.</summary>
    public static JumpTarget? Parse(int pageSize, string? letter, int? year, int? month, out string? error)
    {
        error = null;
        if (pageSize < 1 || pageSize > MaxPageSize)
        {
            error = "invalid-page-size";
            return null;
        }

        var hasLetter = !string.IsNullOrEmpty(letter);
        var hasMonth = year.HasValue || month.HasValue;
        if (hasLetter == hasMonth)
        {
            error = "invalid-target";
            return null;
        }

        if (hasLetter)
        {
            var c = letter!.Length == 1 ? char.ToUpperInvariant(letter[0]) : '\0';
            if (c is (>= 'A' and <= 'Z') or '#')
            {
                return new LetterTarget(c);
            }

            error = "invalid-target";
            return null;
        }

        if (year is not { } y || month is not { } m || y < MinYear || y > MaxYear || m < 1 || m > 12)
        {
            error = "invalid-target";
            return null;
        }

        return new MonthTarget(y, m);
    }
}
