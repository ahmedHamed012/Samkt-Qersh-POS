using System.Globalization;
using System.Text;

namespace FishRestaurant.Shared.Text;

/// <summary>
/// Arabic text helpers (ERD §5 note): search normalisation and digit handling, so that
/// "جمبرى", "جمبري" and "جَمبري" all match, and "١٢٠٫٥٠" parses as 120.50.
/// </summary>
public static class ArabicText
{
    /// <summary>
    /// Normalises text for searching: removes diacritics and tatweel, unifies alef forms (أ إ آ ٱ → ا),
    /// ة → ه, ى → ي, converts Arabic-Indic and Persian digits to Western digits, lower-cases Latin
    /// letters and collapses whitespace.
    /// </summary>
    public static string NormalizeForSearch(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var raw in text.Trim())
        {
            if (IsDiacriticOrTatweel(raw))
            {
                continue;
            }

            if (char.IsWhiteSpace(raw))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(raw switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                _ => char.ToLowerInvariant(ToWesternDigit(raw)),
            });
        }

        return builder.ToString();
    }

    /// <summary>True when every word of <paramref name="query"/> occurs in <paramref name="normalizedText"/> (already normalised).</summary>
    public static bool Matches(string normalizedText, string? query)
    {
        var normalizedQuery = NormalizeForSearch(query);
        if (normalizedQuery.Length == 0)
        {
            return true;
        }

        foreach (var word in normalizedQuery.Split(' '))
        {
            if (!normalizedText.Contains(word, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Converts Arabic-Indic (٠-٩) and Persian (۰-۹) digits, the Arabic decimal separator (٫) and comma to invariant form.</summary>
    public static string ToWesternDigits(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            builder.Append(ch switch
            {
                '٫' or ',' or '،' => '.',
                '٬' => ',',
                _ => ToWesternDigit(ch),
            });
        }

        return builder.ToString();
    }

    /// <summary>Parses a money or quantity value typed with Western or Arabic digits. Thousands separators are not accepted.</summary>
    public static bool TryParseDecimal(string? text, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var invariant = ToWesternDigits(text.Trim());
        return decimal.TryParse(invariant, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    private static char ToWesternDigit(char ch) => ch switch
    {
        >= '٠' and <= '٩' => (char)('0' + (ch - '٠')),
        >= '۰' and <= '۹' => (char)('0' + (ch - '۰')),
        _ => ch,
    };

    private static bool IsDiacriticOrTatweel(char ch) =>
        ch is (>= 'ً' and <= 'ٟ') or 'ٰ' or 'ـ';
}
