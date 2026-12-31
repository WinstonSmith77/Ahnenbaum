using System.Globalization;
using Ahnenbaum.Web;
using Ahnenbaum.Web.Components;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Ahnenbaum.Tests;

public sealed class PersonHoverTextTests : IDisposable
{
    private readonly CultureInfo previousCulture = CultureInfo.CurrentCulture;
    private readonly CultureInfo previousUiCulture = CultureInfo.CurrentUICulture;
    private readonly StringLocalizer<SharedResource> localizer = new(new ResourceManagerStringLocalizerFactory(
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
    [InlineData("en", "Relationship: Uncle · 3")]
    [InlineData("de", "Beziehung: Onkel · 3")]
    [InlineData("da", "Slægtskab: Onkel · 3")]
    public void Tells_the_relationship_right_below_the_name(string culture, string expected)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        var max = P(1, "Max", "Doe");
        max.BirthDate = "1850";
        Assert.Equal($"Max Doe\n{expected}\n* 1850",
            PersonHoverText.Build(max, [], new Dictionary<int, Person>(), localizer, relation: $"{localizer["Uncle"]} · 3"));
    }

    [Fact]
    public void Leaves_out_a_birth_name_that_is_the_last_name()
    {
        var max = P(1, "Max", "Doe");
        max.BirthName = max.LastName;
        Assert.Equal("Max Doe", PersonHoverText.Build(max, [], new Dictionary<int, Person>(), localizer));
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
        Assert.Equal("Photo of Max “Opa” Doe", PersonHoverText.PhotoText(max, null, localizer, "Opa"));
    }

    [Fact]
    public void The_picture_of_a_couple_names_both()
    {
        var (max, ann) = (P(1, "Max", "Doe"), P(2, "Ann", "Smith"));

        Assert.Equal("Photo of Max Doe & Ann Smith, created 4 July 1985", PersonHoverText.PhotoText(max, ann, new DateOnly(1985, 7, 4), localizer));
        Assert.Equal("Photo of Max Doe & Ann Smith", PersonHoverText.PhotoText(max, ann, null, localizer));
    }

    [Fact]
    public void Names_the_jubilee_between_wedding_and_divorce()
    {
        var marriage = new Marriage { Person1Id = 1, Person2Id = 2, Date = "1 MAY 1900", Divorced = true, DivorceDate = "1930" };

        Assert.Equal("married 1 May 1900, silver wedding after 25 years, divorced 1930",
            PersonHoverText.MarriageText(marriage, localizer, PersonHoverText.Jubilee(marriage, P(1, "Max", "Doe"), P(2, "Ann", "Smith"))));
    }

    [Theory]
    [InlineData("en", "Taken 14 July 1985, 12:30\nCanon EOS 5D\nSoftware: GIMP\nTaken at 52.52000, -13.40500\n3,000 × 2,000 px · 1.5 MB")]
    [InlineData("de", "Aufgenommen 14. Juli 1985, 12:30\nCanon EOS 5D\nSoftware: GIMP\nAufgenommen bei 52.52000, -13.40500\n3.000 × 2.000 px · 1,5 MB")]
    public void Tells_what_a_photo_file_says_about_itself(string culture, string expected)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
        var jpeg = TestJpeg.Create(true, (3000, 2000), new() { [0x0110] = "Canon EOS 5D", [0x0131] = "GIMP" }, new() { [0x9003] = "1985:07:14 12:30:45" },
            new() { [1] = "N", [2] = new[] { 52.0, 31.0, 12.0 }, [3] = "W", [4] = new[] { 13.0, 24.0, 18.0 } });

        Assert.Equal(expected, PhotoMetadataText.Build(PhotoDetails.Of([.. jpeg, .. new byte[1536 * 1024 - jpeg.Length]]), localizer));
    }

    [Fact]
    public void Tells_a_scan_and_a_photo_without_data_apart()
    {
        var scan = TestJpeg.Create(true, null, [], new() { [0x9004] = "2001:03:03 10:00:00" });

        Assert.Equal("Scanned 3 March 2001\n1 KB", PhotoMetadataText.Build(PhotoDetails.Of(scan), localizer));
        Assert.Equal("2 KB\nNo camera data", PhotoMetadataText.Build(PhotoDetails.Of([0xFF, 0xD8, 0xFF, 0xE0, .. new byte[2048]]), localizer));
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
