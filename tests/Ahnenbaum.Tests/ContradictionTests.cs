using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class ContradictionTests
{
    private static readonly DateOnly Today = new(2026, 6, 15);

    private static string[] Texts(IReadOnlyCollection<Person> people, params Marriage[] marriages)
    {
        var found = Contradiction.Find(people, marriages, Today);
        Assert.All(found, c => Assert.Contains(c.Text, Contradiction.TextKeys));
        return [.. found.Select(c => c.Text)];
    }

    [Theory]
    [InlineData("1850", "1849", "died before being born")]
    [InlineData("MAR 1850", "1850", null)]
    [InlineData("ABT 1850", "1846", null)]
    [InlineData("ABT 1850", "1844", "died before being born")]
    [InlineData("AFT 1850", "BEF 1851", "died before being born")]
    [InlineData("2027", null, "born in the future")]
    [InlineData("2026", null, null)]
    [InlineData("1990", "16 JUN 2026", "died in the future")]
    [InlineData("1 JAN 1850", "31 DEC 1970", null)]
    [InlineData("1 JAN 1850", "1 JAN 1971", "lived longer than {0} years")]
    [InlineData("1850", "1972", "lived longer than {0} years")]
    [InlineData("1850", null, null)]
    [InlineData("spring 1850", "1700", null)]
    [InlineData("AFT 9999", "BEF 001", null)]
    [InlineData("EST 9999", "EST 001", "born in the future", "died before being born")]
    public void Checks_the_life_of_a_person(string? birth, string? death, params string?[]? expected) =>
        Assert.Equal((expected ?? []).OfType<string>(), Texts([new() { Id = 1, FirstName = "Max", BirthDate = birth, DeathDate = death }]));

    [Theory]
    [InlineData("1850", null, "1849", "born before the father, {0}", "born before the mother, {0}")]
    [InlineData("1850", null, "1860", "the father, {0}, was younger than {1} at the birth", "the mother, {0}, was younger than {1} at the birth")]
    [InlineData("1850", null, "1862", null, null)]
    [InlineData("1850", null, "1906", null, null)]
    [InlineData("1850", null, "1907", null, "the mother, {0}, was older than {1} at the birth")]
    [InlineData("1850", null, "1932", "the father, {0}, was older than {1} at the birth", "the mother, {0}, was older than {1} at the birth")]
    [InlineData("1850", "1 JAN 1880", "1 AUG 1880", null, "born after the death of the mother, {0}")]
    [InlineData("1850", "1 JAN 1880", "1 JAN 1881", "born long after the death of the father, {0}", "born after the death of the mother, {0}")]
    [InlineData("1850", "1880", "1880", null, null)]
    public void Compares_a_child_with_its_parents(string parentBirth, string? parentDeath, string childBirth, string? forFather, string? forMother)
    {
        var parent = new Person { Id = 1, FirstName = "Kim", BirthDate = parentBirth, DeathDate = parentDeath };

        Assert.Equal(new[] { forFather }.OfType<string>(), Texts([parent, new() { Id = 2, FirstName = "Max", BirthDate = childBirth, FatherId = 1 }]));
        Assert.Equal(new[] { forMother }.OfType<string>(), Texts([parent, new() { Id = 2, FirstName = "Max", BirthDate = childBirth, MotherId = 1 }]));
    }

    [Fact]
    public void Finds_parents_of_the_wrong_sex() =>
        Assert.Equal(["the father, {0}, is recorded as female", "the mother, {0}, is recorded as male"], Texts(
        [
            new() { Id = 1, FirstName = "Mary", Sex = Sex.Female },
            new() { Id = 2, FirstName = "John", Sex = Sex.Male },
            new() { Id = 3, FirstName = "Max", FatherId = 1, MotherId = 2 },
        ]));

    [Theory]
    [InlineData("1870", null)]
    [InlineData("1840", null, "married before the birth of {0}")]
    [InlineData("1910", null, "married after the death of {0}")]
    [InlineData("1870", "1869", "divorced before the wedding")]
    [InlineData("1870", "1870")]
    public void Compares_a_marriage_with_the_lives_of_the_spouses(string wedding, string? divorce, params string[] expected) =>
        Assert.Equal(expected, Texts(
            [new() { Id = 1, FirstName = "John", BirthDate = "1850", DeathDate = "1900" }, new() { Id = 2, FirstName = "Mary" }],
            new Marriage { Id = 1, Person1Id = 1, Person2Id = 2, Date = wedding, Divorced = divorce is not null, DivorceDate = divorce }));

    [Fact]
    public void Names_the_people_and_links_to_the_form()
    {
        Person[] people = [new() { Id = 1, FirstName = "John", BirthDate = "1850" }, new() { Id = 2, FirstName = "Mary", BirthDate = "1840", FatherId = 1 }];
        var found = Contradiction.Find(people, [new() { Id = 7, Person1Id = 1, Person2Id = 2, Date = "1845" }], Today);

        Assert.Equal([("Mary", "person/2/edit"), ("John & Mary", "marriage/7/edit?personId=1")], found.Select(c => (c.Who, c.EditUrl)));
        Assert.All(found, c => Assert.Equal(["John"], c.Args));
    }
}
