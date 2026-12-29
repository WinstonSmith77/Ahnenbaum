using System.Globalization;
using System.Text.RegularExpressions;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>Converts the free-text dates of the app to GEDCOM 5.5.1 date values.</summary>
public static partial class GedcomDate
{
    /// <summary>The months as GEDCOM writes them, from January on.</summary>
    internal static readonly string[] MonthCodes =
        ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];

    // The names of all UI languages, as the forms show dates in the language of the reader and read them back;
    // all of them always count, as family dates are often copied from documents in another language.
    private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jan"] = 1, ["january"] = 1, ["januar"] = 1, ["jänner"] = 1,
        ["feb"] = 2, ["february"] = 2, ["februar"] = 2,
        ["mar"] = 3, ["march"] = 3, ["mär"] = 3, ["mrz"] = 3, ["märz"] = 3, ["marts"] = 3,
        ["apr"] = 4, ["april"] = 4,
        ["may"] = 5, ["mai"] = 5, ["maj"] = 5,
        ["jun"] = 6, ["june"] = 6, ["juni"] = 6,
        ["jul"] = 7, ["july"] = 7, ["juli"] = 7,
        ["aug"] = 8, ["august"] = 8,
        ["sep"] = 9, ["sept"] = 9, ["september"] = 9,
        ["oct"] = 10, ["october"] = 10, ["okt"] = 10, ["oktober"] = 10,
        ["nov"] = 11, ["november"] = 11,
        ["dec"] = 12, ["december"] = 12, ["dez"] = 12, ["dezember"] = 12,
    };

    /// <summary>
    /// Returns e.g. "12 MAR 1850" or "ABT 1850". Text that is not clearly a date is kept
    /// as a GEDCOM date phrase in parentheses, so that nothing is lost or guessed. So are dates that
    /// mean no day at all: "between 1860 and 1850", "after 9999".
    /// </summary>
    public static string Convert(string text)
    {
        text = Whitespace().Replace(text, " ").Trim();

        if (ParseDate(text) is { } exact)
        {
            return exact;
        }

        var between = Between().Match(text);
        if (!between.Success)
        {
            between = YearRange().Match(text);
        }

        if (between.Success
            && ParseDate(between.Groups["from"].Value) is { } from
            && ParseDate(between.Groups["to"].Value) is { } to
            && GenealogyDate.Range(from).Earliest <= GenealogyDate.Range(to).Latest)
        {
            return $"BET {from} AND {to}";
        }

        foreach (var (pattern, keyword) in new[] { (About(), "ABT"), (Estimated(), "EST"), (Before(), "BEF"), (After(), "AFT") })
        {
            var match = pattern.Match(text);
            if (match.Success && ParseDate(match.Groups["date"].Value) is { } date
                && GenealogyDate.Range($"{keyword} {date}") is not (null, null))
            {
                return $"{keyword} {date}";
            }
        }

        return $"({text})";
    }

    /// <summary>
    /// Parses a single date. Dates like 03/12/1850 are not accepted, because day and month can be confused.
    /// </summary>
    private static string? ParseDate(string text)
    {
        text = text.Trim();
        foreach (var pattern in new[] { YearOnly(), MonthYear(), DayMonthYear(), MonthDayYear(), NumericDate(), IsoDate() })
        {
            var match = pattern.Match(text);
            if (!match.Success)
            {
                continue;
            }

            var year = Number(match.Groups["year"].Value);
            if (year == 0)
            {
                return null;
            }

            var yearText = year.ToString("000", CultureInfo.InvariantCulture);

            if (!match.Groups["month"].Success)
            {
                return yearText;
            }

            var monthText = match.Groups["month"].Value;
            var month = char.IsAsciiDigit(monthText[0]) ? Number(monthText) : Months.GetValueOrDefault(monthText);
            if (month is < 1 or > 12)
            {
                return null;
            }

            if (!match.Groups["day"].Success)
            {
                return $"{MonthCodes[month - 1]} {yearText}";
            }

            var day = Number(match.Groups["day"].Value);
            if (day < 1 || day > DateTime.DaysInMonth(year, month))
            {
                return null;
            }

            return $"{day} {MonthCodes[month - 1]} {yearText}";
        }

        return null;
    }

    private static int Number(string digits) => int.Parse(digits, CultureInfo.InvariantCulture);

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^(?<year>[0-9]{3,4})$", Options)]
    private static partial Regex YearOnly();

    [GeneratedRegex(@"^(?<month>\p{L}+)\.?,? (?<year>[0-9]{3,4})$", Options)]
    private static partial Regex MonthYear();

    [GeneratedRegex(@"^(?<day>[0-9]{1,2})(\.|st|nd|rd|th)? ?(?<month>\p{L}+)\.?,? (?<year>[0-9]{3,4})$", Options)]
    private static partial Regex DayMonthYear();

    [GeneratedRegex(@"^(?<month>\p{L}+)\.? (?<day>[0-9]{1,2})(st|nd|rd|th)?,? (?<year>[0-9]{3,4})$", Options)]
    private static partial Regex MonthDayYear();

    [GeneratedRegex(@"^(?<day>[0-9]{1,2})\. ?(?<month>[0-9]{1,2})\. ?(?<year>[0-9]{3,4})$", Options)]
    private static partial Regex NumericDate();

    [GeneratedRegex(@"^(?<year>[0-9]{4})-(?<month>[0-9]{2})(-(?<day>[0-9]{2}))?$", Options)]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"^(between|bet\.?|zwischen|mellem) (?<from>.+?) (and|und|og|&) (?<to>.+)$", Options)]
    private static partial Regex Between();

    [GeneratedRegex(@"^(?<from>[0-9]{4}) ?[-–] ?(?<to>[0-9]{4})$", Options)]
    private static partial Regex YearRange();

    [GeneratedRegex(@"^(~ ?|(ca|c|abt|approx)\. ?|(about|abt|around|circa|ca|approx|approximately|um|etwa|omkring|cirka) )(?<date>.+)$", Options)]
    private static partial Regex About();

    [GeneratedRegex(@"^(estimated|est\.?|geschätzt|anslået) (?<date>.+)$", Options)]
    private static partial Regex Estimated();

    [GeneratedRegex(@"^(before|bef\.?|vor|før) (?<date>.+)$", Options)]
    private static partial Regex Before();

    [GeneratedRegex(@"^(after|aft\.?|nach|efter) (?<date>.+)$", Options)]
    private static partial Regex After();
}
