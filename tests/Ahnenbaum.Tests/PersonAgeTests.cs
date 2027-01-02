using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class PersonAgeTests
{
    private static readonly DateOnly Today = new(2026, 6, 15);

    [Theory]
    [InlineData("15 JUN 1950", 76, false)]
    [InlineData("16 JUN 1950", 75, false)] // The birthday is tomorrow.
    [InlineData("1950", 76, true)]
    [InlineData("ABT 1950", 76, true)]
    [InlineData("15 JUN 2026", 0, false)]
    public void Tells_the_age_of_the_living(string birth, int years, bool about) =>
        Assert.Equal(new PersonAge(years, about, AtDeath: false), PersonAge.Of(new() { BirthDate = birth }, Today));

    [Theory]
    [InlineData("12 MAR 1850", "11 MAR 1890", 39, false)]
    [InlineData("12 MAR 1850", "12 MAR 1890", 40, false)]
    [InlineData("1850", "1890", 40, true)] // 39 or 40
    [InlineData("12 MAR 1850", "DEC 1890", 40, false)] // Certain without the day.
    [InlineData("BET 1850 AND 1854", "1 JAN 1890", 38, true)] // 35 to 40
    public void Tells_the_age_at_death(string birth, string death, int years, bool about) =>
        Assert.Equal(new PersonAge(years, about, AtDeath: true), PersonAge.Of(new() { BirthDate = birth, DeathDate = death }, Today));

    [Theory]
    [InlineData(null, "1890", null)]
    [InlineData("1900", null, null)] // Dead long ago, but nobody knows since when.
    [InlineData("1950", null, "Springfield")]
    [InlineData("1850", "AFT 1890", null)]
    [InlineData("BET 1800 AND 1850", "1890", null)]
    [InlineData("1890", "1850", null)]
    public void Tells_nothing_that_is_not_known(string? birth, string? death, string? deathPlace) =>
        Assert.Null(PersonAge.Of(new() { BirthDate = birth, DeathDate = death, DeathPlace = deathPlace }, Today));
}
