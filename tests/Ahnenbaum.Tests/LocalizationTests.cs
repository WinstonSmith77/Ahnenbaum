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

    [GeneratedRegex("""L\["((?:[^"\\]|\\.)*)"[,\]]""")]
    private static partial Regex LocalizerKey();

    [Theory]
    [MemberData(nameof(Translations))]
    public void Every_text_of_the_pages_is_translated(string culture)
    {
        var translated = Keys(culture);
        var used = ComponentFiles()
            .SelectMany(f => LocalizerKey().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .ToHashSet();

        Assert.NotEmpty(used);
        Assert.Empty(used.Where(k => !translated.Contains(k)).Order());
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Messages_from_the_services_are_translated(string culture)
    {
        var translated = Keys(culture);
        var messages = new[] { "PersonService*.cs", "GroupService.cs" }
            .SelectMany(pattern => Directory.EnumerateFiles(Path.Combine(WebProject, "Services"), pattern))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "return \"([^\"]+)\";"))
            .Select(m => m.Groups[1].Value)
            .Concat(new[] { "JsonDump.cs", "JsonTree.cs", "BackupService.cs" }
                .SelectMany(f => Regex.Matches(File.ReadAllText(Path.Combine(WebProject, "Services", f)), "\\(null, \"([^\"]+)\"\\)"))
                .Select(m => m.Groups[1].Value))
            .Concat(ComponentFiles()
                .SelectMany(f => Regex.Matches(File.ReadAllText(f), "[eE]rror = \"([^\"]+)\";").Select(m => m.Groups[1].Value)))
            .Concat(Enumerable.Range(1, 30).Select(n => Ahnenbaum.Web.Services.Pedigree.Relationship(n)).Where(r => !r.Contains('×')))
            .Concat(["Please enter a first name.", "The first names are too long (at most 200 characters)."])
            .Concat(Ahnenbaum.Web.Data.GenealogyDate.TextKeys)
            .Concat(Contradiction.TextKeys).Concat(ChangeHistory.TextKeys).Concat(["Undone: {0}", "Redone: {0}", "Photo of {0}, created {1}", "created {0}"])
            .Concat(Ahnenbaum.Web.Services.WeddingJubilee.All.Select(j => j.Name)).Append("{0} after {1} years")
            // The names of relationships: every text in Kinship.cs starts with a capital letter or a placeholder.
            .Concat(Regex.Matches(File.ReadAllText(Path.Combine(WebProject, "Services", "Kinship.cs")), "(?<!name=)\"([A-Z{][^\"]*)\"").Select(m => m.Groups[1].Value))
            .Concat(["Date of birth", "Date of death", "Date of marriage", "Date of divorce"])
            .Distinct();

        var missing = messages.Where(m => !translated.Contains(m)).ToList();
        Assert.Empty(missing);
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
