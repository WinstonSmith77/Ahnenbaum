using System.Globalization;
using Ahnenbaum.Web.Components.Pages;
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
    /// What is shown when hovering over a person in a tree, one fact per line: name and birth name, birth, death,
    /// marriages, the date of the photo, the beginning of the notes, and last <paramref name="hint"/> (what a click does).
    /// </summary>
    public static string Build(Person p, IEnumerable<Marriage> marriages, IReadOnlyDictionary<int, Person> people,
        IStringLocalizer L, string? hint = null, DateOnly? photoCreated = null)
    {
        var lines = new List<string>
        {
            p.BirthName is null ? p.FullName : $"{p.FullName} {L["née {0}", p.BirthName.Name]}",
        };

        var birth = Home.DateAndPlace(p.BirthDate, p.BirthPlace);
        if (birth.Length > 0)
        {
            lines.Add($"* {birth}");
        }

        var death = Home.DateAndPlace(p.DeathDate, p.DeathPlace);
        if (death.Length > 0)
        {
            lines.Add($"† {death}");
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

        if (photoCreated is { } created)
        {
            lines.Add(PhotoText(created, L));
        }

        if (!string.IsNullOrWhiteSpace(p.Notes))
        {
            var notes = string.Join(' ', p.Notes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            lines.Add(notes.Length > NotesLength ? notes[..NotesLength].TrimEnd() + " …" : notes);
        }

        if (hint is not null)
        {
            lines.Add("");
            lines.Add(hint);
        }
        return string.Join('\n', lines);
    }

    /// <summary>E.g. "Photo created 14 July 1985", in the same form as the other dates.</summary>
    public static string PhotoText(DateOnly created, IStringLocalizer L) => L["Photo created {0}",
        GenealogyDate.Format(created.ToString("d MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant())!];

    /// <summary>The highest wedding jubilee the couple reached until today, their divorce or the first death.</summary>
    public static WeddingJubilee? Jubilee(Marriage m, Person spouse1, Person spouse2) =>
        WeddingJubilee.Of(m, spouse1, spouse2, DateOnly.FromDateTime(DateTime.Today));

    /// <summary>E.g. "married 12 March 1850 in Springfield, silver wedding after 25 years, divorced 1880".</summary>
    public static string MarriageText(Marriage m, IStringLocalizer L, WeddingJubilee? jubilee = null)
    {
        var married = Home.DateAndPlace(m.Date, m.Place);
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
