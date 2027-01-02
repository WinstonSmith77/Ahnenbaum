using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class GoldenYearsTests
{
    private static readonly DateOnly Today = new(2026, 6, 15);

    [Theory]
    [InlineData("1 MAY 1950", "1 MAY 1960", true)]
    [InlineData("1 MAY 1950", "30 APR 1960", false)]
    [InlineData("1950", "1960", false)] // Perhaps only nine years.
    [InlineData("1950", "1961", true)]
    [InlineData("1 MAY 1960", "1 MAY 1950", false)] // The spouse was the one left.
    [InlineData(null, "1960", false)]
    [InlineData("AFT 1900", "1960", false)] // Nobody knows how long after.
    [InlineData("unknown", "1960", false)]
    public void Counts_from_the_death_of_the_spouse_to_their_own(string? spouse, string death, bool expected) =>
        Assert.Equal(expected, Has(new() { BirthDate = "1880", DeathDate = death }, spouse));

    [Theory]
    [InlineData("1940", "15 JUN 2016", true)]
    [InlineData("1940", "16 JUN 2016", false)]
    [InlineData("1900", "1950", false)] // Must be dead by now, but nobody knows since when.
    [InlineData(null, "1950", false)]
    public void Counts_until_today_for_the_living(string? birth, string spouse, bool expected) =>
        Assert.Equal(expected, Has(new() { BirthDate = birth }, spouse));

    [Fact]
    public void A_divorced_spouse_does_not_count() =>
        Assert.False(Has(new() { BirthDate = "1880", DeathDate = "1990" }, "1950", divorced: true));

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)] // Divorced: it does not matter when they died.
    [InlineData("1955", false, true)]
    public void The_death_of_every_spouse_must_be_known(string? deathOfSecond, bool divorced, bool expected)
    {
        var people = new[] { new Person { Id = 1, BirthDate = "1880", DeathDate = "1970" }, new Person { Id = 2, DeathDate = "1920" }, new Person { Id = 3, DeathDate = deathOfSecond } };
        Marriage[] marriages = [new() { Person1Id = 1, Person2Id = 2 }, new() { Person1Id = 3, Person2Id = 1, Divorced = divorced }];

        Assert.Equal(expected, GoldenYears.Has(people[0], marriages, people.ToDictionary(p => p.Id), Today));
    }

    private static bool Has(Person person, string? deathOfSpouse, bool divorced = false)
    {
        person.Id = 1;
        var spouse = new Person { Id = 2, DeathDate = deathOfSpouse };
        return GoldenYears.Has(person, [new() { Person1Id = 2, Person2Id = 1, Divorced = divorced }], new Dictionary<int, Person> { [1] = person, [2] = spouse }, Today);
    }
}
