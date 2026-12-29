using Ahnenbaum.Web.Data;
using Microsoft.Extensions.Localization;

namespace Ahnenbaum.Web.Components;

/// <summary>Short texts and signs for people, shared by the pages and forms.</summary>
public static class PersonText
{
    public static string Symbol(Person p) => p.Sex switch
    {
        Sex.Male => "♂",
        Sex.Female => "♀",
        _ => "○",
    };

    /// <summary>E.g. "12 March 1850 in Springfield"; only the date or the place if the other one is missing.</summary>
    public static string DateAndPlace(string? date, string? place, IStringLocalizer L)
    {
        var shown = GenealogyDate.Format(date);
        return string.IsNullOrWhiteSpace(place) ? shown ?? ""
            : string.IsNullOrWhiteSpace(shown) ? place
            : L["{0} in {1}", shown, place];
    }

    /// <summary>Name and life dates, as in the dropdowns; people not saved yet (negative id) are marked as new.</summary>
    public static string WithDates(Person p, IStringLocalizer L)
    {
        var text = string.IsNullOrEmpty(p.LifeDates) ? p.FullName : $"{p.FullName} ({p.LifeDates})";
        return p.Id < 0 ? $"{text} – {L["new"]}" : text;
    }

    /// <summary>The names of both spouses.</summary>
    public static string Couple(Person spouse1, Person spouse2) => $"{spouse1.FullName} & {spouse2.FullName}";

    /// <summary>A text with a number in it, in the singular or plural; both are UI text keys.</summary>
    public static string Count(this IStringLocalizer L, int n, string singular, string plural) => L[n == 1 ? singular : plural, n];
}
