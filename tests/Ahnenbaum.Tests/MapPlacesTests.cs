using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class MapPlacesTests
{
    private static Person P(int id, string? place, string? born = null) =>
        new() { Id = id, FirstName = $"P{id}", BirthPlace = place, BirthDate = born };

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
}
