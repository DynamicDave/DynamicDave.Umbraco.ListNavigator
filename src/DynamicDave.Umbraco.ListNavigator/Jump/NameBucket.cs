using System.Globalization;
using System.Text;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>Maps a name to its jump-bar bucket: A-Z or '#'. Accents are dropped and a few Latin letters folded (see <see cref="Fold"/>).</summary>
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
            return upper is >= 'A' and <= 'Z' ? upper : Fold(upper);
        }

        return Hash;
    }

    /// <summary>
    /// Latin letters that do not decompose under FormD, under the letter an editor files them with (and that a
    /// Latin1_General collation sorts them with): Æ → A, Ø/Œ → O, ß → S, Ł → L, Đ/Ð → D, Þ → T.
    /// </summary>
    private static char Fold(char upper) => upper switch
    {
        'Æ' => 'A',
        'Ø' or 'Œ' => 'O',
        'ß' or 'ẞ' => 'S',
        'Ł' => 'L',
        'Đ' or 'Ð' => 'D',
        'Þ' => 'T',
        _ => Hash,
    };

    /// <summary>'#' = 0, 'A' = 1 ... 'Z' = 26.</summary>
    public static int Rank(char bucket) => bucket is >= 'A' and <= 'Z' ? bucket - 'A' + 1 : 0;
}
