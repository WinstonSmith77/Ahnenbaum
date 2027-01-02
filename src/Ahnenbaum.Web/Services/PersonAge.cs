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

        var dead = !string.IsNullOrWhiteSpace(person.DeathDate) || !string.IsNullOrWhiteSpace(person.DeathPlace);
        var (firstEnd, lastEnd) = (today, today);
        if (dead)
        {
            if (GenealogyDate.Range(person.DeathDate) is not ({ } firstDeath, { } lastDeath))
            {
                return null;
            }

            (firstEnd, lastEnd) = (firstDeath, lastDeath);
        }
        else if (lastBirth.Year + LongestLife < today.Year)
        {
            return null;
        }

        // Nobody dies before their birth: if both were in 1850, the age was 0.
        var (least, most) = (Math.Max(FullYears(lastBirth, firstEnd), 0), FullYears(firstBirth, lastEnd));
        if (lastEnd < firstBirth || most - least > MostYearsOpen)
        {
            return null;
        }

        return new((least + most + 1) / 2, least != most || GenealogyDate.IsVague(person.BirthDate) || GenealogyDate.IsVague(person.DeathDate), dead);
    }

    /// <summary>The birthdays from one day to another.</summary>
    private static int FullYears(DateOnly from, DateOnly to)
    {
        var years = to.Year - from.Year;
        return years > 0 && from.AddYears(years) > to ? years - 1 : years;
    }
}
