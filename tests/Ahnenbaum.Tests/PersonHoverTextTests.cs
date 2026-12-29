using System.Globalization;
using Ahnenbaum.Web;
using Ahnenbaum.Web.Components;
using Ahnenbaum.Web.Data;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Ahnenbaum.Tests;

public sealed class PersonHoverTextTests : IDisposable
{
    private readonly CultureInfo previousCulture = CultureInfo.CurrentCulture;
    private readonly CultureInfo previousUiCulture = CultureInfo.CurrentUICulture;
    private readonly IStringLocalizer localizer = new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
        Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

    public PersonHoverTextTests() => CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("en");

    public void Dispose()
    {
        CultureInfo.CurrentCulture = previousCulture;
        CultureInfo.CurrentUICulture = previousUiCulture;
    }

    private static Person P(int id, string first, string last) => new() { Id = id, FirstName = first, LastName = new LastName { Name = last } };

    [Fact]
    public void Long_notes_are_not_cut_in_the_middle_of_an_emoji()
    {
        var person = P(1, "Max", "Doe");
        person.Notes = new string('x', PersonHoverText.NotesLength - 1) + "🌳 and more";
        Assert.EndsWith("x …", PersonHoverText.Build(person, [], new Dictionary<int, Person>(), localizer), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "12 MAR 1850", "Aarhus", "married 12 March 1850 in Aarhus")]
    [InlineData("de", "12 MAR 1850", "Aarhus", "verheiratet 12. März 1850 in Aarhus")]
    [InlineData("da", "12 MAR 1850", "Aarhus", "gift 12. marts 1850 i Aarhus")]
    [InlineData("da", "1850", " ", "gift 1850")]
    [InlineData("da", null, "Aarhus", "gift Aarhus")]
    [InlineData("da", null, null, "")]
    public void Joins_date_and_place_in_the_UI_language(string culture, string? date, string? place, string expected)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        Assert.Equal(expected, PersonHoverText.MarriageText(new() { Date = date, Place = place }, localizer));
    }

    [Fact]
    public void Lists_birth_death_marriages_notes_and_the_hint()
    {
        var max = P(1, "Max", "Doe");
        max.BirthName = new LastName { Name = "Miller" };
        max.BirthDate = "12 MAR 1850";
        max.BirthPlace = "Springfield";
        max.DeathDate = "1920";
        max.Notes = "Farmer.\n  Moved to the city.";
        var ann = P(2, "Ann", "Smith");
        var eve = P(3, "Eve", "Brown");
        var people = new[] { max, ann, eve }.ToDictionary(p => p.Id);
        Marriage[] marriages =
        [
            new() { Id = 1, Person1Id = 1, Person2Id = 2, Date = "1875", Divorced = true, DivorceDate = "1880" },
            new() { Id = 2, Person1Id = 3, Person2Id = 1 },
            // Not his: left out.
            new() { Id = 3, Person1Id = 2, Person2Id = 3 },
        ];

        var text = PersonHoverText.Build(max, marriages, people, localizer, "Click me.");

        Assert.Equal(
            """
            Max Doe née Miller
            * 12 March 1850 in Springfield
            † 1920
            ⚭ Ann Smith (married 1875, divorced 1880)
            ⚭ Eve Brown
            Farmer. Moved to the city.

            Click me.
            """.ReplaceLineEndings("\n"),
            text);
    }

    [Theory]
    [InlineData("12 MAR 1850", "Springfield", "* 12 March 1850 in Springfield")]
    [InlineData("1850", null, "* 1850")]
    [InlineData(null, "Springfield", "* Springfield")]
    [InlineData(null, " ", null)]
    public void Tells_date_and_place_of_birth(string? date, string? place, string? expected) =>
        Assert.Equal(expected, PersonHoverText.BirthText(new() { BirthDate = date, BirthPlace = place }, localizer));

    [Fact]
    public void Says_what_is_not_sure()
    {
        var max = new Person
        {
            FirstNames = ["Max", "Karl"], FirstNameCertainties = [Certainty.Sure, Certainty.SpellingDoubts], BirthDate = "1850",
            Certainty = new() { BirthDate = Certainty.Doubts },
        };

        Assert.Equal("Max Karl\n* 1850\nUncertain – Karl: Spelling doubts, Date of birth: Doubts",
            PersonHoverText.Build(max, [], new Dictionary<int, Person>(), localizer));
        CultureInfo.CurrentUICulture = new CultureInfo("de");
        Assert.Equal(["Karl: Schreibweise unsicher", "Geburtsdatum: Zweifelhaft"], CertaintyText.Uncertain(max, localizer).Select(u => u.Text));
    }

    [Fact]
    public void The_picture_has_a_text_of_its_own()
    {
        var max = P(1, "Max", "Doe");

        Assert.Equal("Photo of Max Doe, created 4 July 1985", PersonHoverText.PhotoText(max, new DateOnly(1985, 7, 4), localizer));
        Assert.Equal("created 4 July 1985", PersonHoverText.PhotoCreatedText(new DateOnly(1985, 7, 4), localizer));
        Assert.Equal("Photo of Max Doe", PersonHoverText.PhotoText(max, null, localizer));
        Assert.Equal("Photo of Max „Opa“ Doe", PersonHoverText.PhotoText(max, null, localizer, "Opa"));
    }

    [Fact]
    public void Shortens_long_notes()
    {
        var max = P(1, "Max", "Doe");
        max.Notes = new string('x', PersonHoverText.NotesLength + 50);

        var lines = PersonHoverText.Build(max, [], new Dictionary<int, Person> { [1] = max }, localizer).Split('\n');

        Assert.Equal(["Max Doe", new string('x', PersonHoverText.NotesLength) + " …"], lines);
    }
}
