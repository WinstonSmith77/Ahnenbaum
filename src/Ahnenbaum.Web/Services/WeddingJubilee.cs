using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>A usual wedding jubilee. The name is a resource key; the CSS class gives its color.</summary>
public sealed record WeddingJubilee(int Years, string Name, string CssClass)
{
    public static readonly IReadOnlyList<WeddingJubilee> All =
    [
        new(25, "silver wedding", "silver"),
        new(30, "pearl wedding", "pearl"),
        new(40, "ruby wedding", "ruby"),
        new(50, "golden wedding", "golden"),
        new(60, "diamond wedding", "diamond"),
        new(65, "blue sapphire wedding", "sapphire"),
        new(70, "platinum wedding", "platinum"),
        new(75, "crown jewel wedding", "crown"),
    ];

    /// <summary>Older people without a date of death are taken as dead at an unknown time.</summary>
    private const int LongestLife = 110;

    /// <summary>The same for people without a date of birth: this many years after the wedding.</summary>
    private const int LongestMarriage = 85;

    /// <summary>
    /// The highest jubilee the couple reached: before the first of them died, before a divorce, or until today.
    /// Vague dates count only as far as they are certain ("1900" may be January or December);
    /// null when no jubilee was reached or the end of the marriage is unknown.
    /// </summary>
    public static WeddingJubilee? Of(Marriage marriage, Person spouse1, Person spouse2, DateOnly today)
    {
        if (GenealogyDate.Range(marriage.Date).Latest is not { } wedding)
            return null;

        var end = today;
        if (marriage.Divorced && !EndsAt(GenealogyDate.Range(marriage.DivorceDate).Earliest))
            return null;

        foreach (var spouse in new[] { spouse1, spouse2 })
        {
            if (IsDead(spouse, wedding, today) && !EndsAt(GenealogyDate.Range(spouse.DeathDate).Earliest))
                return null;
        }

        var years = end.Year - wedding.Year;
        if (years > 0 && wedding.AddYears(years) > end)
            years--;
        return All.LastOrDefault(j => j.Years <= years);

        bool EndsAt(DateOnly? date)
        {
            if (date is not { } known)
                return false;
            if (known < end)
                end = known;
            return true;
        }
    }

    private static bool IsDead(Person p, DateOnly wedding, DateOnly today)
    {
        if (!string.IsNullOrWhiteSpace(p.DeathDate) || !string.IsNullOrWhiteSpace(p.DeathPlace))
            return true;
        return GenealogyDate.Range(p.BirthDate).Latest is { } birth
            ? birth.Year + LongestLife < today.Year
            : wedding.Year + LongestMarriage < today.Year;
    }
}
