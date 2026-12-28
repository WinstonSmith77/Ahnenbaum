using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>A place with everyone born there, the oldest first.</summary>
public record BirthPlace(string Name, IReadOnlyList<Person> People);

/// <summary>A child born elsewhere than one or both of the parents.</summary>
public record BirthMove(string From, string To, IReadOnlyList<Person> Parents, Person Child);

/// <summary>What the map of the family view shows.</summary>
public static class BirthPlaces
{
    /// <summary>The places of birth of <paramref name="people"/> in alphabetical order.</summary>
    public static List<BirthPlace> Of(IEnumerable<Person> people) => people
        .Where(p => !string.IsNullOrWhiteSpace(p.BirthPlace))
        .GroupBy(p => p.BirthPlace!.Trim())
        .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
        .Select(g => new BirthPlace(g.Key, g.OrderBy(Born).ThenBy(p => p.FullName, StringComparer.CurrentCultureIgnoreCase).ToList()))
        .ToList();

    /// <summary>From the place of birth of each parent to that of the child, unless they are the same or one is unknown. Parents born at the same place share a move.</summary>
    public static List<BirthMove> Moves(IReadOnlyCollection<Person> people)
    {
        var byId = people.ToDictionary(p => p.Id);
        return people
            .Where(child => !string.IsNullOrWhiteSpace(child.BirthPlace))
            .OrderBy(Born)
            .SelectMany(child => child.ParentIds
                .Where(byId.ContainsKey)
                .Select(id => byId[id])
                .Where(parent => !string.IsNullOrWhiteSpace(parent.BirthPlace) && parent.BirthPlace.Trim() != child.BirthPlace!.Trim())
                .GroupBy(parent => parent.BirthPlace!.Trim())
                .Select(g => new BirthMove(g.Key, child.BirthPlace!.Trim(), g.ToList(), child)))
            .ToList();
    }

    /// <summary>For sorting; those without a clear date come last.</summary>
    private static DateOnly Born(Person p)
    {
        var (earliest, latest) = GenealogyDate.Range(p.BirthDate);
        return earliest ?? latest ?? DateOnly.MaxValue;
    }
}
