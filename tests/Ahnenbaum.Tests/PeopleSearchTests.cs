using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class PeopleSearchTests
{
    private static PeopleSearch Parse(string typed) => PeopleSearch.Parse(typed, "male", "female");

    [Theory]
    [InlineData("", "", false, false, "")]
    [InlineData("  van  der Berg ", "van der Berg", false, false, "van der Berg")]
    [InlineData("male", "", true, false, "male")]
    [InlineData("Doe FEMALE", "Doe", false, true, "female Doe")]
    [InlineData("female male", "", true, true, "male female")]
    [InlineData("Malente", "Malente", false, false, "Malente")]
    public void The_words_for_a_sex_are_told_from_the_rest(string typed, string text, bool male, bool female, string written)
    {
        var search = Parse(typed);

        Assert.Equal(new PeopleSearch(text, male, female), search);
        Assert.Equal(written, search.Write("male", "female"));
    }

    [Theory]
    [InlineData("", "Jane John Kim")]
    [InlineData("male", "John")]
    [InlineData("female", "Jane")]
    [InlineData("male female", "Jane John")]
    [InlineData("doe", "Jane John Kim")]
    [InlineData("roe", "Jane")]
    [InlineData("male roe", "")]
    [InlineData("springf", "John")]
    [InlineData("male springf", "John")]
    public void Finds_by_sex_name_birth_name_and_place(string typed, string found)
    {
        var doe = new LastName { Name = "Doe" };
        Person[] people =
        [
            new() { FirstNames = ["Jane"], LastName = doe, BirthName = new LastName { Name = "Roe" }, Sex = Sex.Female },
            new() { FirstNames = ["John"], LastName = doe, DeathPlace = "Springfield", Sex = Sex.Male },
            new() { FirstNames = ["Kim"], LastName = doe },
        ];

        Assert.Equal(found, string.Join(' ', people.Where(Parse(typed).Finds).Select(p => p.FirstName)));
    }
}
