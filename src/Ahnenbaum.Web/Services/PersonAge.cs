using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>How old somebody is or was when they died, in full years. <paramref name="About"/>: their dates do not tell it exactly.</summary>
public sealed record PersonAge(int Years, bool About, bool AtDeath)
{
    /// <summary>Older people without a date of death are taken as dead at an unknown time.</summary>
    public const int LongestLife = 110;

    /// <summary>Dates that leave more years open than this say too little about the age.</summary>
    private const int MostYearsOpen = 10;

    /// <summary>Null when the birth is unknown, or when somebody is dead but nobody knows since when.</summary>
    public static PersonAge? Of(Person person, DateOnly today)
    {
        if (GenealogyDate.Range(person.BirthDate) is not ({ } firstBirth, { } lastBirth))
        {
            return null;
        }

        if (LivedUntil(person, today) is not ({ } firstEnd, { } lastEnd))
        {
            return null;
        }

        // Nobody dies before their birth: if both were in 1850, the age was 0.
        var (least, most) = (Math.Max(FullYears(lastBirth, firstEnd), 0), FullYears(firstBirth, lastEnd));
        if (lastEnd < firstBirth || most - least > MostYearsOpen)
        {
            return null;
        }

        return new((least + most + 1) / 2, least != most || GenealogyDate.IsVague(person.BirthDate) || GenealogyDate.IsVague(person.DeathDate), IsDead(person));
    }

    /// <summary>The earliest and the latest possible day of their death, or today for the living; null when somebody must be dead but nobody knows since when.</summary>
    public static (DateOnly? First, DateOnly? Last)? LivedUntil(Person person, DateOnly today) =>
        IsDead(person) ? GenealogyDate.Range(person.DeathDate)
        : GenealogyDate.Range(person.BirthDate).Latest is { } birth && birth.Year + LongestLife >= today.Year ? (today, today)
        : null;

    private static bool IsDead(Person person) => !string.IsNullOrWhiteSpace(person.DeathDate) || !string.IsNullOrWhiteSpace(person.DeathPlace);

    /// <summary>The birthdays from one day to another.</summary>
    public static int FullYears(DateOnly from, DateOnly to)
    {
        var years = to.Year - from.Year;
        return years > 0 && from.AddYears(years) > to ? years - 1 : years;
    }
}
