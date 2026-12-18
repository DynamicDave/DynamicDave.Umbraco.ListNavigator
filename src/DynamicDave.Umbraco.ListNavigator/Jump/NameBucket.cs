using System.Globalization;
using System.Text;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>Maps a name to its jump-bar bucket: A-Z or '#'.</summary>
public static class NameBucket
{
    public const char Hash = '#';

    public static char Of(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return Hash;
        }

        // Normalise only the first text element so a long name stays cheap.
        var length = StringInfo.GetNextTextElementLength(name);
        var decomposed = name[..length].Normalize(NormalizationForm.FormD);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var upper = char.ToUpperInvariant(c);
            return upper is >= 'A' and <= 'Z' ? upper : Hash;
        }

        return Hash;
    }

    /// <summary>'#' = 0, 'A' = 1 ... 'Z' = 26.</summary>
    public static int Rank(char bucket) => bucket is >= 'A' and <= 'Z' ? bucket - 'A' + 1 : 0;
}
