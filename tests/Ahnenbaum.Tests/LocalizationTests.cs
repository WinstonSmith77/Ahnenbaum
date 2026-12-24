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

    private static HashSet<string> GermanKeys() =>
        XDocument.Load(Path.Combine(WebProject, "Resources", "SharedResource.de.resx"))
            .Root!.Elements("data").Select(d => (string)d.Attribute("name")!).ToHashSet();

    [GeneratedRegex("""L\["((?:[^"\\]|\\.)*)"[,\]]""")]
    private static partial Regex LocalizerKey();

    [Fact]
    public void Every_text_of_the_pages_has_a_German_translation()
    {
        var german = GermanKeys();
        var used = Directory.EnumerateFiles(Path.Combine(WebProject, "Components"), "*.razor", SearchOption.AllDirectories)
            .SelectMany(f => LocalizerKey().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .ToHashSet();

        Assert.NotEmpty(used);
        Assert.Empty(used.Where(k => !german.Contains(k)).Order());
    }

    [Fact]
    public void Messages_from_the_services_have_a_German_translation()
    {
        var german = GermanKeys();
        var messages = new[] { "PersonService.cs", "GroupService.cs" }
            .SelectMany(f => Regex.Matches(File.ReadAllText(Path.Combine(WebProject, "Services", f)), "return \"([^\"]+)\";"))
            .Select(m => m.Groups[1].Value)
            .Concat(new[] { "JsonDump.cs", "JsonTree.cs", "BackupService.cs" }
                .SelectMany(f => Regex.Matches(File.ReadAllText(Path.Combine(WebProject, "Services", f)), "\\(null, \"([^\"]+)\"\\)"))
                .Select(m => m.Groups[1].Value))
            .Concat(Directory.EnumerateFiles(Path.Combine(WebProject, "Components"), "*.razor", SearchOption.AllDirectories)
                .SelectMany(f => Regex.Matches(File.ReadAllText(f), "[eE]rror = \"([^\"]+)\";").Select(m => m.Groups[1].Value)))
            .Concat(Enumerable.Range(1, 30).Select(n => Ahnenbaum.Web.Services.Pedigree.Relationship(n)).Where(r => !r.Contains('×')))
            .Concat(["Please enter a first name.", "The first names are too long (at most 200 characters)."])
            .Concat(Ahnenbaum.Web.Data.GenealogyDate.TextKeys)
            .Concat(ChangeHistory.TextKeys).Concat(["Undone: {0}", "Redone: {0}", "Photo of {0}, created {1}", "created {0}"])
            .Concat(Ahnenbaum.Web.Services.WeddingJubilee.All.Select(j => j.Name)).Append("{0} after {1} years")
            // The names of relationships: every text in Kinship.cs starts with a capital letter or a placeholder.
            .Concat(Regex.Matches(File.ReadAllText(Path.Combine(WebProject, "Services", "Kinship.cs")), "(?<!name=)\"([A-Z{][^\"]*)\"").Select(m => m.Groups[1].Value))
            .Concat(["Date of birth", "Date of death", "Date of marriage", "Date of divorce"])
            .Distinct();

        var missing = messages.Where(m => !german.Contains(m)).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void Keys_differ_in_more_than_case()
    {
        // The resource manager ignores the case of keys, so such a pair would lose one of its translations.
        var keys = XDocument.Load(Path.Combine(WebProject, "Resources", "SharedResource.de.resx"))
            .Root!.Elements("data").Select(d => (string)d.Attribute("name")!);
        var clashes = keys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.Empty(clashes);
    }

    [Fact]
    public void German_texts_are_loaded_and_English_is_the_fallback()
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
            Assert.Equal("Großcousine", ChildOfGreatUncle(Sex.Female));

            CultureInfo.CurrentUICulture = new CultureInfo("en");
            Assert.Equal("Save", localizer["Save"]);
            Assert.Equal("Cousin", Cousin(Sex.Male));
            Assert.Equal("Cousin", Cousin(Sex.Female));
            Assert.Equal("Cousin, 1× removed", ChildOfGreatUncle(Sex.Female));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        string Cousin(Sex sex) => Kinship.Blood(2, 2, sex).Text(localizer);
        string ChildOfGreatUncle(Sex sex) => Kinship.Blood(3, 2, sex).Text(localizer);
    }
}
