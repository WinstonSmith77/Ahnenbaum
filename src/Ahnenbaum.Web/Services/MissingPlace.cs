using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

public enum MissingPlaceKind
{
    Birth,
    Death,
    Marriage,
}

/// <summary>A place that is not recorded yet: of the birth or death of <paramref name="Person"/>, or of their marriage with <paramref name="Spouse"/>.</summary>
public record MissingPlace(MissingPlaceKind Kind, Person Person, Person? Spouse = null, Marriage? Marriage = null)
{
    /// <summary>
    /// All missing places, person by person in the order of <paramref name="people"/>, then the marriages.
    /// The place of death is only missing if there is a date of death: others may still be alive.
    /// </summary>
    public static List<MissingPlace> Find(IReadOnlyCollection<Person> people, IEnumerable<Marriage> marriages)
    {
        var result = new List<MissingPlace>();
        foreach (var p in people)
        {
            if (string.IsNullOrWhiteSpace(p.BirthPlace))
            {
                result.Add(new(MissingPlaceKind.Birth, p));
            }

            if (string.IsNullOrWhiteSpace(p.DeathPlace) && !string.IsNullOrWhiteSpace(p.DeathDate))
            {
                result.Add(new(MissingPlaceKind.Death, p));
            }
        }

        var byId = people.ToDictionary(p => p.Id);
        foreach (var m in marriages.Where(m => string.IsNullOrWhiteSpace(m.Place)))
        {
            if (byId.TryGetValue(m.Person1Id, out var first) && byId.TryGetValue(m.Person2Id, out var second))
            {
                result.Add(new(MissingPlaceKind.Marriage, first, second, m));
            }
        }

        return result;
    }
}
