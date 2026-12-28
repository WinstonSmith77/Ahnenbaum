using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>What happened at a place: a birth, a death, or the marriage of <paramref name="Person"/> and <paramref name="Spouse"/>.</summary>
public record PlaceEvent(PlaceKind Kind, Person Person, Person? Spouse, string? Date);

/// <summary>A place with what happened there: births, then marriages, then deaths, the oldest first.</summary>
public record MapPlace(string Name, IReadOnlyList<PlaceEvent> Events);

/// <summary>A child born elsewhere than one or both of the parents.</summary>
public record BirthMove(string From, string To, IReadOnlyList<Person> Parents, Person Child);

/// <summary>What the map of the family view shows.</summary>
public static class MapPlaces
{
    private static readonly PlaceKind[] Order = [PlaceKind.Birth, PlaceKind.Marriage, PlaceKind.Death];

    /// <summary>
    /// The places of the given <paramref name="kinds"/> in the lives of <paramref name="people"/>, in alphabetical order.
    /// </summary>
    public static List<MapPlace> Of(IReadOnlyCollection<Person> people, IEnumerable<Marriage> marriages, IReadOnlyCollection<PlaceKind> kinds)
    {
        var byId = people.ToDictionary(p => p.Id);
        var events = people.Select(p => (Place: p.BirthPlace, Event: new PlaceEvent(PlaceKind.Birth, p, null, p.BirthDate)))
            .Concat(people.Select(p => (Place: p.DeathPlace, Event: new PlaceEvent(PlaceKind.Death, p, null, p.DeathDate))))
            .Concat(marriages
                .Where(m => byId.ContainsKey(m.Person1Id) && byId.ContainsKey(m.Person2Id))
                .Select(m => (m.Place, Event: new PlaceEvent(PlaceKind.Marriage, byId[m.Person1Id], byId[m.Person2Id], m.Date))));
        return events
            .Where(e => !string.IsNullOrWhiteSpace(e.Place) && kinds.Contains(e.Event.Kind))
            .GroupBy(e => e.Place!.Trim(), e => e.Event)
            .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new MapPlace(g.Key, g
                .OrderBy(e => Array.IndexOf(Order, e.Kind))
                .ThenBy(e => Day(e.Date))
                .ThenBy(e => e.Person.FullName, StringComparer.CurrentCultureIgnoreCase)
                .ToList()))
            .ToList();
    }

    /// <summary>From the place of birth of each parent to that of the child, unless they are the same or one is unknown. Parents born at the same place share a move.</summary>
    public static List<BirthMove> Moves(IReadOnlyCollection<Person> people)
    {
        var byId = people.ToDictionary(p => p.Id);
        return people
            .Where(child => !string.IsNullOrWhiteSpace(child.BirthPlace))
            .OrderBy(child => Day(child.BirthDate))
            .SelectMany(child => child.ParentIds
                .Where(byId.ContainsKey)
                .Select(id => byId[id])
                .Where(parent => !string.IsNullOrWhiteSpace(parent.BirthPlace) && parent.BirthPlace.Trim() != child.BirthPlace!.Trim())
                .GroupBy(parent => parent.BirthPlace!.Trim())
                .Select(g => new BirthMove(g.Key, child.BirthPlace!.Trim(), g.ToList(), child)))
            .ToList();
    }

    /// <summary>For sorting; what has no clear date comes last.</summary>
    private static DateOnly Day(string? date)
    {
        var (earliest, latest) = GenealogyDate.Range(date);
        return earliest ?? latest ?? DateOnly.MaxValue;
    }
}
