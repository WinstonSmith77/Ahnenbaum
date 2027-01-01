using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class GedcomExporterTests
{
    private static Person P(int id, int? father = null, int? mother = null) =>
        new() { Id = id, FirstName = $"Person{id}", LastName = new LastName { Name = "Doe" }, FatherId = father, MotherId = mother };

    private static string[] Export(params Person[] people) =>
        GedcomExporter.Export(people).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Returns the lines of one record, without its first line.</summary>
    private static string[] Record(string[] lines, string start) =>
        lines.SkipWhile(l => l != start).Skip(1).TakeWhile(l => !l.StartsWith('0')).ToArray();

    [Fact]
    public void Writes_header_and_trailer()
    {
        var lines = Export();

        Assert.Equal("0 HEAD", lines[0]);
        Assert.Contains("2 VERS 5.5.1", lines);
        Assert.Contains("2 FORM LINEAGE-LINKED", lines);
        Assert.Contains("1 CHAR UTF-8", lines);
        Assert.Contains("0 @U1@ SUBM", lines);
        Assert.Equal("0 TRLR", lines[^1]);
    }

    [Fact]
    public void Leaves_out_births_and_deaths_nothing_is_known_about() =>
        Assert.DoesNotContain(Export(P(1)), l => l.StartsWith("1 BIRT", StringComparison.Ordinal) || l.StartsWith("1 DEAT", StringComparison.Ordinal));

    [Theory]
    [InlineData(Sex.Female, Sex.Male)]
    [InlineData(Sex.Female, Sex.Unknown)]
    [InlineData(Sex.Unknown, Sex.Male)]
    public void The_husband_of_a_couple_without_children_follows_from_their_sex(Sex first, Sex second)
    {
        var (one, two) = (P(1), P(2));
        (one.Sex, two.Sex) = (first, second);
        var lines = GedcomExporter.Export([one, two], [new Marriage { Id = 1, Person1Id = 1, Person2Id = 2 }]).Split("\r\n");

        Assert.Equal(["1 HUSB @I2@", "1 WIFE @I1@", "1 MARR Y"], Record(lines, "0 @F1@ FAM"));
    }

    [Fact]
    public void Writes_all_data_of_a_person()
    {
        var lines = Export(new Person
        {
            Id = 7,
            FirstName = "Anna",
            LastName = new LastName { Name = "Example" },
            BirthName = new LastName { Name = "Sample" },
            Sex = Sex.Female,
            BirthDate = "about 1850",
            BirthPlace = "Köln",
            DeathPlace = "Hamburg",
            Notes = "First line\nSecond line",
        });

        Assert.Equal(
            new[]
            {
                "1 NAME Anna /Sample/", "2 TYPE birth",
                "1 NAME Anna /Example/", "2 TYPE married",
                "1 SEX F",
                "1 BIRT", "2 DATE ABT 1850", "2 PLAC Köln",
                "1 DEAT", "2 PLAC Hamburg",
                "1 NOTE First line", "2 CONT Second line",
            },
            Record(lines, "0 @I7@ INDI"));
    }

    [Fact]
    public void Writes_a_birth_name_that_is_the_last_name_once()
    {
        var person = P(1);
        person.BirthName = person.LastName;
        Assert.Equal(["1 NAME Person1 /Doe/"], Record(Export(person), "0 @I1@ INDI").Where(l => l.Contains("NAME") || l.Contains("TYPE")));
    }

    [Fact]
    public void Siblings_share_a_family_and_half_siblings_do_not()
    {
        var lines = Export(P(1, 3, 4), P(2, 3, 4), P(3), P(4), P(5, 3));

        Assert.Equal(new[] { "1 HUSB @I3@", "1 WIFE @I4@", "1 CHIL @I1@", "1 CHIL @I2@" }, Record(lines, "0 @F1@ FAM"));
        Assert.Equal(new[] { "1 HUSB @I3@", "1 CHIL @I5@" }, Record(lines, "0 @F2@ FAM"));
        Assert.Contains("1 FAMC @F1@", Record(lines, "0 @I2@ INDI"));
        Assert.Contains("1 FAMS @F1@", Record(lines, "0 @I3@ INDI"));
        Assert.Contains("1 FAMS @F2@", Record(lines, "0 @I3@ INDI"));
    }

    [Fact]
    public void Ignores_parents_that_do_not_exist() =>
        Assert.DoesNotContain(Export(P(1, 99)), l => l.Contains("FAM"));

    [Fact]
    public void Escapes_special_characters()
    {
        var person = P(1);
        person.LastName = new LastName { Name = "Doe/Roe" };
        person.BirthPlace = "a@b\n0 TRLR";

        var record = Record(Export(person), "0 @I1@ INDI");

        Assert.Contains("1 NAME Person1 /Doe-Roe/", record);
        Assert.Contains("2 PLAC a@@b 0 TRLR", record);
    }

    [Fact]
    public void Splits_long_notes_without_losing_text()
    {
        var person = P(1);
        person.Notes = string.Concat(Enumerable.Repeat("Some words, me@example.org and 🌳. ", 40)) + "End";

        var lines = Export(person);
        var text = string.Concat(lines
            .Where(l => l.StartsWith("1 NOTE ", StringComparison.Ordinal) || l.StartsWith("2 CONC ", StringComparison.Ordinal))
            .Select(l => l["1 NOTE ".Length..]));

        Assert.All(lines, l => Assert.True(l.Length <= 253));
        Assert.DoesNotContain(lines, l => l.EndsWith(' '));
        Assert.Equal(person.Notes, text.Replace("@@", "@"));
    }

    [Fact]
    public void File_starts_with_utf8_bom() =>
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'0' }, GedcomExporter.ExportFile([]).Take(4));

    [Theory]
    [InlineData("1850", "1850")]
    [InlineData("12 Mar 1850", "12 MAR 1850")]
    [InlineData("March 12, 1850", "12 MAR 1850")]
    [InlineData("12.03.1850", "12 MAR 1850")]
    [InlineData("3. Oktober 1850", "3 OCT 1850")]
    [InlineData("1850-03-12", "12 MAR 1850")]
    [InlineData("May 1850", "MAY 1850")]
    [InlineData("about 1850", "ABT 1850")]
    [InlineData("ca.1850", "ABT 1850")]
    [InlineData("~1850", "ABT 1850")]
    [InlineData("um 1850", "ABT 1850")]
    [InlineData("before March 1850", "BEF MAR 1850")]
    [InlineData("nach 1850", "AFT 1850")]
    [InlineData("between 1850 and 1855", "BET 1850 AND 1855")]
    [InlineData("1850 – 1855", "BET 1850 AND 1855")]
    [InlineData("03/12/1850", "(03/12/1850)")]
    [InlineData("31 Feb 1850", "(31 Feb 1850)")]
    [InlineData("around Easter", "(around Easter)")]
    [InlineData("1850?", "(1850?)")]
    public void Converts_dates(string text, string expected) =>
        Assert.Equal(expected, GedcomDate.Convert(text));

    [Fact]
    public void Marriage_joins_the_family_of_the_couples_children()
    {
        var father = new Person { Id = 1, FirstName = "John", Sex = Sex.Male };
        var mother = new Person { Id = 2, FirstName = "Mary", Sex = Sex.Female };
        var marriage = new Marriage { Id = 1, Person1Id = 2, Person2Id = 1, Date = "about 1850", Place = "Springfield" };

        var lines = GedcomExporter.Export([father, mother, P(3, 1, 2)], [marriage]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(
            new[] { "1 HUSB @I1@", "1 WIFE @I2@", "1 CHIL @I3@", "1 MARR", "2 DATE ABT 1850", "2 PLAC Springfield" },
            Record(lines, "0 @F1@ FAM"));
        Assert.DoesNotContain("0 @F2@ FAM", lines);
    }

    [Fact]
    public void Marriage_joins_the_family_also_in_the_other_order()
    {
        var output = GedcomExporter.Export([P(1), P(2), P(3, father: 2, mother: 1)], [new Marriage { Id = 1, Person1Id = 1, Person2Id = 2, Date = "1900" }]);

        var lines = output.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Single(lines, l => l.EndsWith(" FAM", StringComparison.Ordinal));
        Assert.Equal(["1 HUSB @I2@", "1 WIFE @I1@", "1 CHIL @I3@", "1 MARR", "2 DATE 1900"], Record(lines, "0 @F1@ FAM"));
    }

    [Fact]
    public void Leaves_out_a_marriage_with_someone_who_does_not_exist() =>
        Assert.DoesNotContain(" FAM", GedcomExporter.Export([P(1)], [new Marriage { Id = 1, Person1Id = 1, Person2Id = 99 }]), StringComparison.Ordinal);

    [Fact]
    public void Childless_and_divorced_marriages_get_their_own_family()
    {
        var john = new Person { Id = 1, FirstName = "John", Sex = Sex.Male };
        var mary = new Person { Id = 2, FirstName = "Mary", Sex = Sex.Female };
        var ann = new Person { Id = 3, FirstName = "Ann" };
        Marriage[] marriages =
        [
            new() { Id = 1, Person1Id = 1, Person2Id = 2, Divorced = true },
            new() { Id = 2, Person1Id = 1, Person2Id = 3, Divorced = true, DivorceDate = "1990" },
        ];

        var lines = GedcomExporter.Export([john, mary, ann], marriages).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(new[] { "1 HUSB @I1@", "1 WIFE @I2@", "1 MARR Y", "1 DIV Y" }, Record(lines, "0 @F1@ FAM"));
        Assert.Equal(new[] { "1 HUSB @I1@", "1 WIFE @I3@", "1 MARR Y", "1 DIV", "2 DATE 1990" }, Record(lines, "0 @F2@ FAM"));
        Assert.Equal(["1 FAMS @F1@", "1 FAMS @F2@"], Record(lines, "0 @I1@ INDI").Where(l => l.Contains("FAMS")));
    }

    [Fact]
    public void Notes_what_is_not_sure()
    {
        var text = GedcomExporter.Export([
            new Person
            {
                Id = 1, FirstNames = ["Johann", "Georg"], FirstNameCertainties = [Certainty.Sure, Certainty.SpellingDoubts], LastName = new LastName { Name = "Doe" },
                BirthDate = "1850", BirthPlace = "Springfield", Sex = Sex.Male,
                Certainty = new() { LastName = Certainty.Doubts, BirthPlace = Certainty.SpellingDoubts, Sex = Certainty.Doubts },
            },
            new Person { Id = 2, FirstNames = ["Anna"], BirthDate = "1852" },
        ]).ReplaceLineEndings("\n");

        Assert.Contains("1 NAME Johann Georg /Doe/\n2 NOTE Georg: spelling doubts\n2 NOTE Doe: doubts\n1 SEX M\n", text, StringComparison.Ordinal);
        Assert.Contains("1 BIRT\n2 DATE 1850\n2 PLAC Springfield\n2 NOTE Place: spelling doubts\n", text, StringComparison.Ordinal);
        Assert.Contains("1 NOTE Sex: doubts\n", text, StringComparison.Ordinal);
        Assert.Equal(4, text.Split('\n').Count(l => l.Contains("NOTE", StringComparison.Ordinal)));
    }

    [Fact]
    public void Writes_the_main_first_name_unless_it_is_the_first()
    {
        var last = new LastName { Name = "Doe" };
        var text = GedcomExporter.Export([
            new Person { Id = 1, FirstNames = ["Johann", "Georg"], MainFirstName = "Georg", LastName = last },
            new Person { Id = 2, FirstNames = ["Anna", "Maria"], LastName = last },
        ]).ReplaceLineEndings("\n");

        Assert.Contains("1 NAME Johann Georg /Doe/\n2 _RUFNAME Georg\n", text, StringComparison.Ordinal);
        Assert.Single(text.Split('\n'), l => l.Contains("_RUFNAME", StringComparison.Ordinal));
    }
}
