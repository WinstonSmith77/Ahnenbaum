using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class WeddingJubileeTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);

    private static int? Years(string? wedding, string? death1 = null, string? death2 = null,
        string? birth1 = null, string? birth2 = null, bool divorced = false, string? divorce = null, string? deathPlace1 = null) =>
        WeddingJubilee.Of(
            new Marriage { Date = wedding, Divorced = divorced, DivorceDate = divorce },
            new Person { BirthDate = birth1, DeathDate = death1, DeathPlace = deathPlace1 },
            new Person { BirthDate = birth2, DeathDate = death2 }, Today)?.Years;

    [Theory]
    [InlineData("23 DEC 2001", 25)] // today
    [InlineData("24 DEC 2001", null)] // tomorrow
    [InlineData("1 MAY 1976", 50)]
    [InlineData("1 MAY 1950", 75)]
    [InlineData("1976", 40)] // may still come this year
    [InlineData(null, null)]
    [InlineData("sometime", null)]
    public void Living_couples_count_until_today(string? wedding, int? expected) => Assert.Equal(expected, Years(wedding));

    [Theory]
    [InlineData("1 MAY 1900", "30 APR 1925", "1980", null)]
    [InlineData("1 MAY 1900", "1 MAY 1925", "1980", 25)]
    [InlineData("1 MAY 1900", "1980", "2 MAY 1950", 50)] // whoever dies first
    [InlineData("1 MAY 1970", "2 JUN 1996", null, 25)] // the other one still lives
    [InlineData("1900", "1925", "1950", null)] // 24 or 25 years
    [InlineData("1900", "1926", "1950", 25)]
    [InlineData("ABT 1900", "AFT 1950", "1960", 50)]
    [InlineData("AFT 1900", "1960", "1960", null)]
    [InlineData("1900", "BEF 1960", "1970", null)]
    [InlineData("BET 1890 AND 1900", "BET 1941 AND 1960", "1970", 40)]
    public void The_first_death_ends_the_count(string wedding, string? death1, string? death2, int? expected) =>
        Assert.Equal(expected, Years(wedding, death1, death2));

    [Theory]
    [InlineData("1 MAY 1925", "25")]
    [InlineData("30 APR 1926", "25")] // not yet 26 years
    [InlineData("1 MAY 1926", "25+")]
    [InlineData("1 MAY 1930", "30")]
    [InlineData("1 MAY 1980", "75+")]
    public void A_plus_marks_a_marriage_longer_than_the_jubilee(string death, string label) =>
        Assert.Equal(label, WeddingJubilee.Of(
            new Marriage { Date = "1 MAY 1900" }, new Person { DeathDate = death }, new Person { DeathDate = "1990" }, Today)?.Label);

    [Fact]
    public void A_divorce_ends_the_count()
    {
        Assert.Equal(25, Years("1 MAY 1970", divorced: true, divorce: "1999"));
        Assert.Null(Years("1 MAY 1970", divorced: true));
        // Both lived until then, even if nobody knows when they died.
        Assert.Equal(25, Years("1 MAY 1900", divorced: true, divorce: "1928", birth1: "1870"));
        Assert.Equal(25, Years("1 MAY 1900", death1: "1927", divorced: true, divorce: "1960"));
    }

    [Theory]
    [InlineData("1 MAY 1900", "30 APR 1907", 6)]
    [InlineData("1900", "1907", 6)] // perhaps 7
    [InlineData("1900", "1900", 0)]
    [InlineData("1900", null, null)] // dead, but nobody knows since when
    [InlineData(null, "1907", null)]
    public void Counts_the_full_years_also_below_the_first_jubilee(string? wedding, string? death, int? expected) =>
        Assert.Equal(expected, WeddingJubilee.YearsMarried(new Marriage { Date = wedding }, new Person { DeathDate = death }, new Person { DeathDate = "1950" }, Today));

    [Fact]
    public void An_unknown_death_gives_no_jubilee()
    {
        Assert.Null(Years("1880", death2: "1950", birth1: "1855"));
        Assert.Null(Years("1880", death2: "1950"));
        Assert.Null(Years("1 MAY 1970", deathPlace1: "Springfield"));
    }
}
