using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class MissingPlaceTests
{
    [Fact]
    public void Finds_births_deaths_and_marriages_without_a_place()
    {
        Person[] people =
        [
            new() { Id = 1, FirstName = "Max", DeathDate = "1920" },
            new() { Id = 2, FirstName = "Mary", BirthPlace = "Springfield" },
            new() { Id = 3, FirstName = "Otto", BirthPlace = " ", DeathDate = "1950", DeathPlace = "Shelbyville" },
        ];
        Marriage[] marriages =
        [
            new() { Id = 1, Person1Id = 1, Person2Id = 2 },
            new() { Id = 2, Person1Id = 2, Person2Id = 3, Place = "Ogdenville" },
        ];

        Assert.Equal(
            [(MissingPlaceKind.Birth, 1, null), (MissingPlaceKind.Death, 1, null), (MissingPlaceKind.Birth, 3, null), (MissingPlaceKind.Marriage, 1, 2)],
            MissingPlace.Find(people, marriages).Select(m => (m.Kind, m.Person.Id, m.Spouse?.Id)));
    }

    [Fact]
    public void Does_not_ask_for_the_place_of_death_without_a_date_of_death() =>
        Assert.Empty(MissingPlace.Find([new() { Id = 1, FirstName = "Max", BirthPlace = "Springfield" }], []));
}
