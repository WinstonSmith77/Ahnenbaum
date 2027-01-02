using System.Globalization;

namespace Ahnenbaum.Web;

public static class Localization
{
    /// <summary>The languages of the UI, each with its flag. The first one is used when nothing else is known.
    /// The flags are pictures, as Windows shows flag emojis only as letters.</summary>
    public static readonly IReadOnlyList<(string Culture, string Name, string Flag)> Languages =
    [
        ("en", "English", "flags/us.svg"),
        ("de", "Deutsch", "flags/de.svg"),
        ("da", "Dansk", "flags/dk.svg"),
    ];

    /// <summary>The guide for users in each language (docs/*.pdf), a file next to the program.</summary>
    public static readonly IReadOnlyDictionary<string, string> Guides = new Dictionary<string, string>
    {
        ["en"] = "Guide.pdf",
        ["de"] = "Anleitung.pdf",
        ["da"] = "Vejledning.pdf",
    };

    public static string[] Cultures => Languages.Select(l => l.Culture).ToArray();

    public static string Current => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
}
