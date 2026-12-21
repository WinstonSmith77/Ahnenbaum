using System.Globalization;
using System.Text.RegularExpressions;
using Ahnenbaum.Web.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Ahnenbaum.Web.Data;

/// <summary>
/// The stored form of dates: GEDCOM 5.5.1 date values such as "12 MAR 1850", "MAR 1850", "1850",
/// "ABT 1850", "EST 1850", "BEF 1850", "AFT 1850" or "BET 1850 AND 1860".
/// Typed text is converted with <see cref="GedcomDate"/>; the UI shows dates in the user's language.
/// </summary>
public static partial class GenealogyDate
{
    /// <summary>Translations of the words around a date; the keys are English, like all UI texts.</summary>
    public static readonly string[] TextKeys = ["about {0}", "estimated {0}", "before {0}", "after {0}", "between {0} and {1}"];

    private static readonly IStringLocalizer Texts =
        new ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance)
            .Create(typeof(SharedResource));

    private static readonly string[] MonthCodes =
        ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];

    /// <summary>
    /// Converts typed text to the stored form. Blank text gives null. Returns false, with the trimmed text,
    /// when the text is not clearly a date.
    /// </summary>
    public static bool TryNormalize(string? text, out string? value)
    {
        value = string.IsNullOrWhiteSpace(text) ? null : Whitespace().Replace(text, " ").Trim();
        if (value is null)
            return true;

        var converted = GedcomDate.Convert(value);
        if (converted.StartsWith('('))
            return false;

        value = converted;
        return true;
    }

    public static bool IsValid(string? text) => TryNormalize(text, out _);

    /// <summary>Shows a stored date in the current UI language, e.g. "12. März 1850" or "about 1850". Unclear text is shown as it is.</summary>
    public static string? Format(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return stored;

        var between = BetweenValue().Match(stored);
        if (between.Success && Single(between.Groups["from"].Value) is { } from && Single(between.Groups["to"].Value) is { } to)
            return Texts["between {0} and {1}", from, to];

        var qualified = QualifiedValue().Match(stored);
        if (qualified.Success && Single(qualified.Groups["date"].Value) is { } date)
        {
            var key = qualified.Groups["keyword"].Value switch
            {
                "ABT" => "about {0}",
                "EST" => "estimated {0}",
                "BEF" => "before {0}",
                _ => "after {0}",
            };
            return Texts[key, date];
        }

        return Single(stored) ?? stored;
    }

    private static string? Single(string value)
    {
        var match = SingleValue().Match(value);
        if (!match.Success)
            return null;

        var culture = CultureInfo.CurrentUICulture;
        var year = match.Groups["year"].Value;
        if (!match.Groups["month"].Success)
            return year;

        var month = culture.DateTimeFormat.GetMonthName(Array.IndexOf(MonthCodes, match.Groups["month"].Value) + 1);
        if (!match.Groups["day"].Success)
            return $"{month} {year}";

        var day = match.Groups["day"].Value;
        return culture.TwoLetterISOLanguageName == "de" ? $"{day}. {month} {year}" : $"{day} {month} {year}";
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^((?<day>[0-9]{1,2}) )?((?<month>JAN|FEB|MAR|APR|MAY|JUN|JUL|AUG|SEP|OCT|NOV|DEC) )?(?<year>[0-9]{3,4})$")]
    private static partial Regex SingleValue();

    [GeneratedRegex(@"^(?<keyword>ABT|EST|BEF|AFT) (?<date>.+)$")]
    private static partial Regex QualifiedValue();

    [GeneratedRegex(@"^BET (?<from>.+) AND (?<to>.+)$")]
    private static partial Regex BetweenValue();
}
