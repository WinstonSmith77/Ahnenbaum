using System.Globalization;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.Extensions.Localization;

namespace Ahnenbaum.Web.Components;

/// <summary>Texts about a person and their marriages, shared by the pages and the trees' hover texts.</summary>
public static class PersonHoverText
{
    /// <summary>The longest part of the notes shown when hovering.</summary>
    public const int NotesLength = 160;

    /// <summary>
    /// What is shown when hovering over a person in a tree, one fact per line: name and birth name,
    /// <paramref name="relation"/> (to the selected person, e.g. "Uncle · 3"), birth, death, age,
    /// what is not sure about these, marriages, the beginning of the notes, and last <paramref name="hint"/> (what a click does).
    /// </summary>
    public static string Build(Person p, IEnumerable<Marriage> marriages, IReadOnlyDictionary<int, Person> people,
        IStringLocalizer L, string? hint = null, string? relation = null)
    {
        var lines = new List<string>
        {
            p.OtherBirthName is { } birthName ? $"{p.FullName} {L["née {0}", birthName.Name]}" : p.FullName,
        };

        if (relation is not null)
        {
            lines.Add($"{L["Relationship"]}: {relation}");
        }

        if (BirthText(p, L) is { } birth)
        {
            lines.Add(birth);
        }

        var death = PersonText.DateAndPlace(p.DeathDate, p.DeathPlace, L);
        if (death.Length > 0)
        {
            lines.Add($"† {death}");
        }

        if (PersonAge.Of(p, DateOnly.FromDateTime(DateTime.Today)) is { } age)
        {
            lines.Add(AgeText(age, L));
        }

        if (CertaintyText.Uncertain(p, L) is { Count: > 0 } uncertain)
        {
            lines.Add($"{L["Uncertain"]} – {string.Join(", ", uncertain.Select(u => u.Text))}");
        }

        foreach (var m in marriages.Where(m => m.Involves(p.Id)))
        {
            if (!people.TryGetValue(m.SpouseOf(p.Id), out var spouse))
            {
                continue;
            }

            var details = MarriageText(m, L, Jubilee(m, p, spouse));
            lines.Add(details.Length > 0 ? $"⚭ {spouse.FullName} ({details})" : $"⚭ {spouse.FullName}");
        }

        if (!string.IsNullOrWhiteSpace(p.Notes))
        {
            var notes = string.Join(' ', p.Notes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            // Not in the middle of an emoji, which is two characters long.
            var end = notes.Length > NotesLength && char.IsHighSurrogate(notes[NotesLength - 1]) ? NotesLength - 1 : NotesLength;
            lines.Add(notes.Length > NotesLength ? notes[..end].TrimEnd() + " …" : notes);
        }

        if (hint is not null)
        {
            lines.Add("");
            lines.Add(hint);
        }
        return string.Join('\n', lines);
    }

    /// <summary>E.g. "* 12 March 1850 in Springfield", only the date or the place if the other one is missing, or null without both.</summary>
    public static string? BirthText(Person p, IStringLocalizer L) =>
        PersonText.DateAndPlace(p.BirthDate, p.BirthPlace, L) is { Length: > 0 } birth ? $"* {birth}" : null;

    /// <summary>E.g. "Age: 76 years" or "Age at death: approximately 40 years".</summary>
    private static string AgeText(PersonAge age, IStringLocalizer L) => L[age.AtDeath ? "Age at death: {0}" : "Age: {0}", YearsText(age, L)];

    /// <summary>E.g. "76 years" or "approximately 40 years".</summary>
    public static string YearsText(PersonAge age, IStringLocalizer L)
    {
        var years = age.Years == 0 ? L["less than a year"].Value : L.Count(age.Years, "{0} year", "{0} years");
        return age.About ? L["approximately {0}", years] : years;
    }

    /// <summary>When a photo was taken, for showing: the entered date, else what its file says; null if neither.</summary>
    public static string? PhotoDay(PhotoInfo photo) =>
        photo.Date is not null ? GenealogyDate.Format(photo.Date) : photo.Created is { } created ? Day(created) : null;

    /// <summary>
    /// What is shown when hovering over the picture itself, e.g. "Photo of Max Doe, created 14 July 1985",
    /// or without the date if the file has none.
    /// </summary>
    public static string PhotoText(Person p, string? day, IStringLocalizer L, string? nickname = null) => day is { } date
        ? L["Photo of {0}, created {1}", p.FullNameWith(nickname), date]
        : L["Photo of {0}", p.FullNameWith(nickname)];

    /// <summary>The same for a photo of a couple, e.g. "Photo of Max Doe &amp; Jane Roe, created 14 July 1985".</summary>
    public static string PhotoText(Person spouse1, Person spouse2, string? day, IStringLocalizer L) => day is { } date
        ? L["Photo of {0}, created {1}", PersonText.Couple(spouse1, spouse2), date]
        : L["Photo of {0}", PersonText.Couple(spouse1, spouse2)];

    /// <summary>The day in the same form as the dates of the people.</summary>
    public static string Day(DateOnly date) =>
        GenealogyDate.Format(date.ToString("d MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant())!;

    /// <summary>The highest wedding jubilee the couple reached until today, their divorce or the first death.</summary>
    public static WeddingJubilee? Jubilee(Marriage m, Person spouse1, Person spouse2) =>
        WeddingJubilee.Of(m, spouse1, spouse2, DateOnly.FromDateTime(DateTime.Today));

    /// <summary>E.g. "married 12 March 1850 in Springfield, silver wedding after 25 years, divorced 1880".</summary>
    public static string MarriageText(Marriage m, IStringLocalizer L, WeddingJubilee? jubilee = null)
    {
        var married = PersonText.DateAndPlace(m.Date, m.Place, L);
        var parts = new List<string>();
        if (married.Length > 0)
        {
            parts.Add(L["married {0}", married]);
        }

        if (jubilee is not null)
        {
            parts.Add(L["{0} after {1} years", L[jubilee.Name], jubilee.Years]);
        }
        // Same word as the checkbox; resource keys ignore case, so the lower-case form is derived.
        if (m.Divorced)
        {
            parts.Add(string.IsNullOrWhiteSpace(m.DivorceDate)
            ? L["Divorced"].Value.ToLower(CultureInfo.CurrentCulture)
            : L["divorced {0}", GenealogyDate.Format(m.DivorceDate)!]);
        }

        return string.Join(", ", parts);
    }
}
