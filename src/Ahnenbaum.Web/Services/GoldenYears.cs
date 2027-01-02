using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>The "ten golden years": who lived at least that long after the death of their spouse.</summary>
public static class GoldenYears
{
    private const int Least = 10;

    /// <summary>
    /// Whether somebody certainly outlived one of their spouses by ten years, until their own death or until today.
    /// A divorced spouse does not count, and neither do dates that leave it open. Nobody has them while the death of one of several spouses is unknown:
    /// that one may still live, or have lived longer.
    /// </summary>
    public static bool Has(Person person, IEnumerable<Marriage> marriages, IReadOnlyDictionary<int, Person> people, DateOnly today)
    {
        var deaths = marriages.Where(m => m.Involves(person.Id) && !m.Divorced)
            .Select(m => people.TryGetValue(m.SpouseOf(person.Id), out var spouse) ? GenealogyDate.Range(spouse.DeathDate).Latest : null)
            .ToList();
        return PersonAge.LivedUntil(person, today)?.First is { } end
            && deaths.TrueForAll(d => d is not null)
            && deaths.Exists(d => PersonAge.FullYears(d!.Value, end) >= Least);
    }
}
