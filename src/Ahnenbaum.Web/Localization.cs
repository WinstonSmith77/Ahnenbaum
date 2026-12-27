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

    public static string[] Cultures => Languages.Select(l => l.Culture).ToArray();

    public static string Current => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
}
