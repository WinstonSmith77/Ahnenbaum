using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class MapPlacesTests
{
    private static Person P(int id, string? place, string? born = null, int? father = null, int? mother = null) =>
        new() { Id = id, FirstName = $"P{id}", BirthPlace = place, BirthDate = born, FatherId = father, MotherId = mother };

    private static readonly PlaceKind[] All = [PlaceKind.Birth, PlaceKind.Marriage, PlaceKind.Death];

    private static IEnumerable<(string, string)> Of(Person[] people, Marriage[] marriages, params PlaceKind[] kinds) =>
        MapPlaces.Of(people, marriages, kinds)
            .Select(p => (p.Name, string.Join(',', p.Events.Select(e => $"{e.Kind.ToString()[0]}{e.Person.Id}{(e.Spouse is null ? "" : $"+{e.Spouse.Id}")}"))));

    [Fact]
    public void Lists_each_place_with_the_births_there_the_oldest_first()
    {
        Person[] people = [P(1, "Springfield"), P(2, "Springfield ", "1900"), P(3, "Ogdenville"), P(4, "Springfield", "ABT 1850"), P(5, " "), P(6, null)];
        Assert.Equal([("Ogdenville", "B3"), ("Springfield", "B4,B2,B1")], Of(people, [], All));
    }

    [Fact]
    public void Shows_the_chosen_kinds()
    {
        Person[] people = [P(1, "Springfield"), P(2, "Shelbyville"), P(3, null)];
        people[0].DeathPlace = "Springfield";
        Marriage[] marriages = [new() { Id = 1, Person1Id = 1, Person2Id = 2, Place = "Springfield" }, new() { Id = 2, Person1Id = 2, Person2Id = 3, Place = "Ogdenville" }];

        Assert.Equal([("Ogdenville", "M2+3"), ("Shelbyville", "B2"), ("Springfield", "B1,M1+2,D1")], Of(people, marriages, All));
        Assert.Equal([("Ogdenville", "M2+3"), ("Springfield", "M1+2")], Of(people, marriages, PlaceKind.Marriage));
        Assert.Equal([("Springfield", "D1")], Of(people, marriages, PlaceKind.Death));
        Assert.Empty(Of(people, marriages));
    }

    [Fact]
    public void Moves_lead_from_the_places_of_the_parents_to_that_of_the_child()
    {
        Person[] people =
        [
            P(1, "Springfield"), P(2, "Springfield"), P(3, "Shelbyville"), P(4, null),
            P(5, "Ogdenville", "1900", 1, 2), P(6, "Ogdenville", "1880", 1, 3),
            // No move: born where the father was, nothing known about the mother or about the child, father not shown.
            P(7, "Springfield", null, 1, 4), P(8, null, null, 1, 2), P(9, "Ogdenville", null, 99),
        ];

        Assert.Equal(
            [("Springfield", "Ogdenville", "1", 6), ("Shelbyville", "Ogdenville", "3", 6), ("Springfield", "Ogdenville", "1,2", 5)],
            MapPlaces.Moves(people).Select(m => (m.From, m.To, string.Join(',', m.Parents.Select(p => p.Id)), m.Child.Id)));
    }
}
