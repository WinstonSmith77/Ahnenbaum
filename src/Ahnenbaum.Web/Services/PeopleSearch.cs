using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// What is typed into the search of the list of people: part of a name or place, and the word for a sex, e.g. "female Doe".
/// The buttons below the search only change this text, so that both always agree.
/// </summary>
/// <param name="Text">The part of a name or place, without the words for a sex.</param>
/// <param name="Male">Whether the word for men is in it.</param>
/// <param name="Female">Whether the word for women is in it.</param>
public sealed record PeopleSearch(string Text, bool Male, bool Female)
{
    /// <summary>Reads the typed text; <paramref name="male"/> and <paramref name="female"/> are the words in the language of the page. They count only as whole words.</summary>
    public static PeopleSearch Parse(string typed, string male, string female)
    {
        var words = typed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        var men = words.RemoveAll(w => w.Equals(male, StringComparison.OrdinalIgnoreCase)) > 0;
        var women = words.RemoveAll(w => w.Equals(female, StringComparison.OrdinalIgnoreCase)) > 0;
        return new(string.Join(' ', words), men, women);
    }

    /// <summary>The text for the search field.</summary>
    public string Write(string male, string female) =>
        string.Join(' ', new[] { Male ? male : "", Female ? female : "", Text }.Where(t => t.Length > 0));

    public bool Finds(Person person) =>
        (!Male && !Female || Male && person.Sex == Sex.Male || Female && person.Sex == Sex.Female)
        && (Text.Length == 0 || new[] { person.FullName, person.BirthName?.Name, person.BirthPlace, person.DeathPlace }
            .Any(s => s?.Contains(Text, StringComparison.CurrentCultureIgnoreCase) == true));
}
