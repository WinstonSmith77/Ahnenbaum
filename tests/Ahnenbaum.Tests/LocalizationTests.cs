using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Ahnenbaum.Web;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Ahnenbaum.Tests;

public partial class LocalizationTests
{
    private static readonly string WebProject = FindWebProject();

    private static string FindWebProject()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Ahnenbaum.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Repository not found."), "src", "Ahnenbaum.Web");
    }

    /// <summary>The components and pages, also their code in files of its own.</summary>
    private static IEnumerable<string> ComponentFiles() =>
        Directory.EnumerateFiles(Path.Combine(WebProject, "Components"), "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".razor" or ".cs");

    /// <summary>The languages with a full translation: all but English, whose texts are the keys.</summary>
    public static TheoryData<string> Translations => [.. Localization.Cultures.Where(c => c != "en")];

    private static List<(string Key, string Text)> Entries(string culture) =>
        XDocument.Load(Path.Combine(WebProject, "Resources", $"SharedResource.{culture}.resx"))
            .Root!.Elements("data").Select(d => ((string)d.Attribute("name")!, (string)d.Element("value")!)).ToList();

    private static HashSet<string> Keys(string culture) => Entries(culture).Select(e => e.Key).ToHashSet();

    [GeneratedRegex(@"\{[0-9]\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(""""
        "((?:[^"\\]|\\.)*)"
        """", RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Literal();

    [GeneratedRegex("""(?<![\w"])(?:L\[|Count\()""")]
    private static partial Regex LocalizerCall();

    /// <summary>
    /// The texts looked up in <paramref name="code"/>: L["…"], L[n == 1 ? "…" : "…", n] and Count(n, "…", "…"), without those of calls inside them,
    /// which are found on their own, and without texts compared with (== "…").
    /// </summary>
    internal static IEnumerable<string> LookedUp(string code)
    {
        foreach (Match call in LocalizerCall().Matches(code))
        {
            var (depth, start, inText) = (1, call.Index + call.Length, false);
            var own = new System.Text.StringBuilder();
            for (var i = start; i < code.Length && depth > 0; i++)
            {
                var c = code[i];
                if (c == '\\' && inText)
                {
                    own.Append(c).Append(code[++i]);
                    continue;
                }

                inText ^= c == '"';
                depth += inText ? 0 : c is '[' or '(' ? 1 : c is ']' or ')' ? -1 : 0;
                if (depth == 1)
                {
                    own.Append(c);
                }
            }

            foreach (Match text in Literal().Matches(own.ToString()))
            {
                if (text.Groups[1].Length > 0 && !own.ToString(0, text.Index).TrimEnd().EndsWith("==", StringComparison.Ordinal))
                {
                    yield return text.Groups[1].Value;
                }
            }
        }
    }

    [Theory]
    [InlineData("""@L["Save"] and @(L["Photo of {0}", name])""", "Save", "Photo of {0}")]
    [InlineData("""L[n == 1 ? "{0} person" : "{0} people", n]""", "{0} person", "{0} people")]
    [InlineData("""L["{0} in {1}", L[x == "a" ? "Tree" : "Map"], Count(n, "{0} entry", "{0} entries")]""", "{0} in {1}", "Tree", "Map", "{0} entry", "{0} entries")]
    [InlineData("""L[error] + Label["No"] + "Other" """)]
    public void Finds_the_texts_that_are_looked_up(string code, params string[] expected) => Assert.Equal(expected, LookedUp(code));

    [Theory]
    [MemberData(nameof(Translations))]
    public void Every_text_of_the_pages_is_translated(string culture)
    {
        var used = ComponentFiles().SelectMany(f => LookedUp(File.ReadAllText(f))).ToHashSet();

        Assert.InRange(used.Count, 200, 2000);
        Assert.Empty(used.Except(Keys(culture)).Order());
    }

    /// <summary>
    /// The sentences in the code of <paramref name="file"/>, which are messages for the user wherever they stand (return, a condition, an assignment):
    /// a capital letter, a space and a full stop. Comments, exceptions and the log are for developers.
    /// </summary>
    private static IEnumerable<string> Messages(string file) =>
        File.ReadLines(file).Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && !line.Contains("throw new", StringComparison.Ordinal)
                && !line.Contains("ogger.Log", StringComparison.Ordinal))
            .SelectMany(line => Literal().Matches(line)).Select(m => m.Groups[1].Value)
            .Where(text => text.Length > 0 && char.IsUpper(text[0]) && text.Contains(' ') && text.EndsWith('.'));

    [Theory]
    [MemberData(nameof(Translations))]
    public void Messages_from_the_services_are_translated(string culture)
    {
        var messages = Directory.EnumerateFiles(Path.Combine(WebProject, "Services"), "*.cs")
            .Append(Path.Combine(WebProject, "Data", "Person.cs")).Concat(ComponentFiles())
            .SelectMany(Messages).ToHashSet();
        // Each of these stood outside of what this test found before.
        Assert.Contains("A selected child already has a mother.", messages);
        Assert.Contains("Please decide first whether to use the photos without a date.", messages);
        Assert.Contains("The photo is too large (at most 20 MB).", messages);
        Assert.Contains("The backup could not be read.", messages);

        Assert.Empty(messages.Except(Keys(culture)).Order());
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Names_and_words_from_the_code_are_translated(string culture)
    {
        var texts = Enumerable.Range(2, 30).Select(n => Pedigree.Relationship(n))
            .Append(QuotedText.TextKey).Concat(GenealogyDate.TextKeys).Concat(Contradiction.TextKeys).Concat(ChangeHistory.TextKeys)
            .Concat(WeddingJubilee.All.Select(j => j.Name))
            .Concat(new FieldCertainties().All().Select(f => f.Field))
            // Those of unclear dates.
            .Concat(["Date of birth", "Date of death", "Date of marriage", "Date of divorce"])
            // The names of relationships: every text in Kinship.cs starts with a capital letter or a placeholder.
            .Concat(Regex.Matches(File.ReadAllText(Path.Combine(WebProject, "Services", "Kinship.cs")), "(?<!name=)\"([A-Z{][^\"]*)\"").Select(m => m.Groups[1].Value));

        Assert.Empty(texts.Except(Keys(culture)).Order());
    }

    [Fact]
    public void No_translation_is_left_over()
    {
        var code = string.Concat(Directory.EnumerateFiles(WebProject, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".cs" or ".razor" && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText));

        var unused = Keys("de").Where(key => !code.Contains($"\"{key.Replace("\"", "\\\"")}\"", StringComparison.Ordinal)).ToList();
        Assert.Empty(unused);
    }

    [Fact]
    public void English_only_has_texts_of_its_own_for_keys_that_exist()
    {
        Assert.Empty(Keys("en").Except(Keys("de")));
        Assert.All(Entries("en"), e => Assert.NotEqual(e.Key, e.Text));
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Translations_have_the_same_keys_and_placeholders(string culture)
    {
        Assert.Empty(Keys("de").Except(Keys(culture)));
        Assert.Empty(Keys(culture).Except(Keys("de")));
        Assert.All(Entries(culture), e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Text), e.Key);
            Assert.Equal(Placeholders(e.Key).Order(), Placeholders(e.Text).Order());
        });

        static HashSet<string> Placeholders(string text) => Placeholder().Matches(text).Select(m => m.Value).ToHashSet();
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Keys_differ_in_more_than_case(string culture)
    {
        // The resource manager ignores the case of keys, so such a pair would lose one of its translations.
        var clashes = Entries(culture).Select(e => e.Key).GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.Empty(clashes);
    }

    [Fact]
    public void Translated_texts_are_loaded_and_English_is_the_fallback()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance);
        var localizer = new StringLocalizer<SharedResource>(factory);

        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            Assert.Equal("Speichern", localizer["Save"]);
            Assert.Equal("3 Generationen", localizer["{0} generations", 3]);
            Assert.Equal("Cousin", Cousin(Sex.Male));
            Assert.Equal("Cousine", Cousin(Sex.Female));
            Assert.Equal("Cousine 2. Grades", Kinship.Blood(3, 3, Sex.Female).Text(localizer));
            Assert.Equal("Großcousin", ChildOfGreatUncle(Sex.Male));
            Assert.Equal(["Großvater", "Großmutter", "Großvater", "Großmutter"], Grandparents());
            Assert.Equal("Großcousine", ChildOfGreatUncle(Sex.Female));

            CultureInfo.CurrentUICulture = new CultureInfo("da-DK");
            Assert.Equal("Gem", localizer["Save"]);
            Assert.Equal("Fætter", Cousin(Sex.Male));
            Assert.Equal("Kusine", Cousin(Sex.Female));
            Assert.Equal("Forælders kusine", ChildOfGreatUncle(Sex.Female));
            Assert.Equal(["Farfar", "Farmor", "Morfar", "Mormor"], Grandparents());

            CultureInfo.CurrentUICulture = new CultureInfo("en");
            Assert.Equal("Save", localizer["Save"]);
            Assert.Equal("Cousin", Cousin(Sex.Male));
            Assert.Equal("Cousin", Cousin(Sex.Female));
            Assert.Equal("Cousin, 1× removed", ChildOfGreatUncle(Sex.Female));
            Assert.Equal(["Grandfather", "Grandmother", "Grandfather", "Grandmother"], Grandparents());
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        string Cousin(Sex sex) => Kinship.Blood(2, 2, sex).Text(localizer);
        // As in the list of ancestors, whose numbers 4 to 7 they are.
        string[] Grandparents() => [.. Enumerable.Range(4, 4).Select(n => localizer[Pedigree.Relationship(n)].Value)];
        string ChildOfGreatUncle(Sex sex) => Kinship.Blood(3, 2, sex).Text(localizer);
    }
}
