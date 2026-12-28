using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class BirthPlacesTests
{
    private static Person P(int id, string? place, string? born = null, int? father = null, int? mother = null) =>
        new() { Id = id, FirstName = $"P{id}", BirthPlace = place, BirthDate = born, FatherId = father, MotherId = mother };

    [Fact]
    public void Lists_each_place_with_the_people_born_there_the_oldest_first() => Assert.Equal(
        [("Ogdenville", "3"), ("Springfield", "4,2,1")],
        BirthPlaces.Of([P(1, "Springfield"), P(2, "Springfield ", "1900"), P(3, "Ogdenville"), P(4, "Springfield", "ABT 1850"), P(5, " "), P(6, null)])
            .Select(p => (p.Name, string.Join(',', p.People.Select(q => q.Id)))));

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
            BirthPlaces.Moves(people).Select(m => (m.From, m.To, string.Join(',', m.Parents.Select(p => p.Id)), m.Child.Id)));
    }
}
