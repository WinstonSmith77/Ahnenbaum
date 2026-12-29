using System.Text;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>Writes people as a GEDCOM 5.5.1 file, the common exchange format of genealogy programs.</summary>
public static class GedcomExporter
{
    // GEDCOM allows 255 characters per line, including level, tag and line break.
    private const int MaxNoteLength = 200;

    /// <summary>Returns the file content as UTF-8 with BOM, so that other programs detect the encoding.</summary>
    public static byte[] ExportFile(IEnumerable<Person> people, IEnumerable<Marriage>? marriages = null) =>
        [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(Export(people, marriages))];

    public static string Export(IEnumerable<Person> people, IEnumerable<Marriage>? marriages = null)
    {
        var all = people.OrderBy(p => p.Id).ToList();
        var ids = all.Select(p => p.Id).ToHashSet();
        var families = FindFamilies(all, ids);
        AddMarriages(families, all, marriages ?? []);
        var familyOfChild = families.SelectMany(f => f.Children, (f, child) => (f, child)).ToDictionary(x => x.child, x => x.f);
        var familiesOfParent = families
            .SelectMany(f => new[] { f.FatherId, f.MotherId }, (f, parent) => (f, parent))
            .Where(x => x.parent is not null)
            .ToLookup(x => x.parent!.Value, x => x.f);

        var output = new StringBuilder();

        Line(output, 0, "HEAD");
        Line(output, 1, "SOUR", "AHNENBAUM");
        Line(output, 2, "NAME", "Ahnenbaum");
        Line(output, 1, "SUBM", "@U1@");
        Line(output, 1, "GEDC");
        Line(output, 2, "VERS", "5.5.1");
        Line(output, 2, "FORM", "LINEAGE-LINKED");
        Line(output, 1, "CHAR", "UTF-8");

        // The format requires a submitter; the app does not know the user's name.
        Line(output, 0, "@U1@ SUBM");
        Line(output, 1, "NAME", "Ahnenbaum user");

        foreach (var person in all)
        {
            Line(output, 0, $"@I{person.Id}@ INDI");
            WriteNames(output, person);
            Line(output, 1, "SEX", person.Sex switch { Sex.Male => "M", Sex.Female => "F", _ => "U" });
            WriteEvent(output, "BIRT", person.BirthDate, person.BirthPlace, person.Certainty.BirthDate, person.Certainty.BirthPlace);
            WriteEvent(output, "DEAT", person.DeathDate, person.DeathPlace, person.Certainty.DeathDate, person.Certainty.DeathPlace);
            if (familyOfChild.TryGetValue(person.Id, out var parents))
            {
                Line(output, 1, "FAMC", $"@F{parents.Number}@");
            }

            foreach (var family in familiesOfParent[person.Id])
            {
                Line(output, 1, "FAMS", $"@F{family.Number}@");
            }

            WriteNotes(output, person.Notes);
            // SEX cannot have a note of its own.
            WriteCertainty(output, 1, "Sex", person.Certainty.Sex);
        }

        foreach (var family in families)
        {
            Line(output, 0, $"@F{family.Number}@ FAM");
            if (family.FatherId is int father)
            {
                Line(output, 1, "HUSB", $"@I{father}@");
            }

            if (family.MotherId is int mother)
            {
                Line(output, 1, "WIFE", $"@I{mother}@");
            }

            foreach (var child in family.Children)
            {
                Line(output, 1, "CHIL", $"@I{child}@");
            }

            WriteMarriage(output, family.Marriage);
        }

        Line(output, 0, "TRLR");
        return output.ToString();
    }

    private sealed record Family(int Number, int? FatherId, int? MotherId, List<int> Children)
    {
        public Marriage? Marriage { get; set; }
    }

    /// <summary>GEDCOM links parents and children through families: one for each distinct pair of parents.</summary>
    private static List<Family> FindFamilies(List<Person> people, HashSet<int> ids)
    {
        return people
            .Select(p => (Child: p.Id, Father: Known(p.FatherId), Mother: Known(p.MotherId)))
            .Where(x => x.Father is not null || x.Mother is not null)
            .GroupBy(x => (x.Father, x.Mother), x => x.Child)
            .Select((g, index) => new Family(index + 1, g.Key.Father, g.Key.Mother, g.ToList()))
            .ToList();

        int? Known(int? id) => id is int value && ids.Contains(value) ? id : null;
    }

    /// <summary>
    /// Attaches each marriage to the family of the couple's children, or adds a family of its own.
    /// GEDCOM 5.5.1 only knows husband and wife, so the roles follow the spouses' sex where it is known.
    /// </summary>
    private static void AddMarriages(List<Family> families, List<Person> people, IEnumerable<Marriage> marriages)
    {
        var byId = people.ToDictionary(p => p.Id);
        foreach (var marriage in marriages.OrderBy(m => m.Id))
        {
            if (!byId.TryGetValue(marriage.Person1Id, out var first) || !byId.TryGetValue(marriage.Person2Id, out var second))
            {
                continue;
            }

            if (first.Sex == Sex.Female || first.Sex != Sex.Male && second.Sex == Sex.Male)
            {
                (first, second) = (second, first);
            }

            // Either way round: without a known sex, the child may name the couple in the other order.
            var family = families.FirstOrDefault(f => f.Marriage is null
                && (f.FatherId == first.Id && f.MotherId == second.Id || f.FatherId == second.Id && f.MotherId == first.Id));
            if (family is null)
            {
                family = new Family(families.Count + 1, first.Id, second.Id, []);
                families.Add(family);
            }

            family.Marriage = marriage;
        }
    }

    private static void WriteMarriage(StringBuilder output, Marriage? marriage)
    {
        if (marriage is null)
        {
            return;
        }

        // "Y" states that the event happened even though nothing more is known about it.
        if (string.IsNullOrWhiteSpace(marriage.Date) && string.IsNullOrWhiteSpace(marriage.Place))
        {
            Line(output, 1, "MARR", "Y");
        }
        else
        {
            WriteEvent(output, "MARR", marriage.Date, marriage.Place);
        }

        if (marriage.Divorced)
        {
            if (string.IsNullOrWhiteSpace(marriage.DivorceDate))
            {
                Line(output, 1, "DIV", "Y");
            }
            else
            {
                WriteEvent(output, "DIV", marriage.DivorceDate, null);
            }
        }
    }

    private static void WriteNames(StringBuilder output, Person person)
    {
        var lastName = person.LastName?.Name ?? "";
        var birthName = person.OtherBirthName?.Name;
        if (string.IsNullOrWhiteSpace(birthName))
        {
            WriteName(lastName, person.Certainty.LastName);
            return;
        }

        // Genealogy programs treat the first name as the main one, which by convention is the birth name.
        WriteName(birthName, person.Certainty.BirthName, "birth");
        if (!string.IsNullOrWhiteSpace(lastName))
        {
            WriteName(lastName, person.Certainty.LastName, "married");
        }

        void WriteName(string last, Certainty certainty, string? type = null)
        {
            Line(output, 1, "NAME", Name(person.FirstName, last));
            if (Person.CleanMainFirstName(person.FirstNames, person.MainFirstName) is { } main)
            {
                // Not in the standard, but the usual tag for it in German genealogy programs.
                Line(output, 2, "_RUFNAME", Text(main));
            }

            if (type is not null)
            {
                Line(output, 2, "TYPE", type);
            }

            for (var i = 0; i < person.FirstNames.Count; i++)
            {
                WriteCertainty(output, 2, Text(person.FirstNames[i]), person.CertaintyOfFirstName(i));
            }

            WriteCertainty(output, 2, Text(last), certainty);
        }
    }

    /// <summary>GEDCOM has no field for this, so it becomes a note, e.g. "Date: doubts".</summary>
    private static void WriteCertainty(StringBuilder output, int level, string field, Certainty certainty)
    {
        if (certainty != Certainty.Sure)
        {
            Line(output, level, "NOTE", $"{field}: {(certainty == Certainty.SpellingDoubts ? "spelling doubts" : "doubts")}");
        }
    }

    private static string Name(string first, string last)
    {
        // Slashes mark the surname and therefore cannot be part of a name.
        first = Text(first).Replace('/', '-');
        last = Text(last).Replace('/', '-');
        return last.Length == 0 ? first : $"{first} /{last}/";
    }

    private static void WriteEvent(
        StringBuilder output, string tag, string? date, string? place, Certainty dateCertainty = default, Certainty placeCertainty = default)
    {
        if (string.IsNullOrWhiteSpace(date) && string.IsNullOrWhiteSpace(place))
        {
            return;
        }

        Line(output, 1, tag);
        if (!string.IsNullOrWhiteSpace(date))
        {
            Line(output, 2, "DATE", Text(GedcomDate.Convert(date)));
        }

        if (!string.IsNullOrWhiteSpace(place))
        {
            Line(output, 2, "PLAC", Text(place));
        }

        WriteCertainty(output, 2, "Date", dateCertainty);
        WriteCertainty(output, 2, "Place", placeCertainty);
    }

    private static void WriteNotes(StringBuilder output, string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return;
        }

        var level = 1;
        var tag = "NOTE";
        foreach (var line in notes.ReplaceLineEndings("\n").Split('\n'))
        {
            var rest = line;
            do
            {
                var length = SplitPosition(rest);
                Line(output, level, tag, Escape(rest[..length]));
                rest = rest[length..];
                level = 2;
                tag = "CONC";
            }
            while (rest.Length > 0);
            tag = "CONT";
        }
    }

    /// <summary>Finds where to break a long line. Not next to a space, as many programs trim lines when reading.</summary>
    private static int SplitPosition(string text)
    {
        if (Escape(text).Length <= MaxNoteLength)
        {
            return text.Length;
        }

        // Every @ is written twice, so half the length always fits.
        var max = text.Contains('@') ? MaxNoteLength / 2 : MaxNoteLength;
        if (text.Length <= max)
        {
            return text.Length;
        }

        for (var i = max; i > 0; i--)
        {
            if (!char.IsWhiteSpace(text[i - 1]) && !char.IsWhiteSpace(text[i]) && !char.IsLowSurrogate(text[i]))
            {
                return i;
            }
        }

        return max;
    }

    /// <summary>Prepares a user's text for a single line.</summary>
    private static string Text(string value) =>
        Escape(string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    private static string Escape(string value) => value.Replace("@", "@@");

    private static void Line(StringBuilder output, int level, string tag, string? value = null)
    {
        output.Append(level).Append(' ').Append(tag);
        if (!string.IsNullOrEmpty(value))
        {
            output.Append(' ').Append(value);
        }

        output.Append("\r\n");
    }
}
