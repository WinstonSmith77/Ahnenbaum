using System.Globalization;

namespace Ahnenbaum.Web;

public static class Localization
{
    /// <summary>The languages of the UI, named with their flag. The first one is used when nothing else is known.</summary>
    public static readonly IReadOnlyList<(string Culture, string Name)> Languages =
    [
        ("en", "🇺🇸 English"),
        ("de", "🇩🇪 Deutsch"),
    ];

    public static string[] Cultures => Languages.Select(l => l.Culture).ToArray();

    public static string Current => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
}
