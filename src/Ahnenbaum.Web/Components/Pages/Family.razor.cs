using System.Globalization;
using System.Text.Json;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.AspNetCore.Components;

namespace Ahnenbaum.Web.Components.Pages;

/// <summary>What the family view shows, and the choices in its toolbar.</summary>
public partial class Family
{
    /// <summary>The selected person, in the middle of the tree; without it nobody is selected, and the tree is that of the largest family.</summary>
    [Parameter] public int? Id { get; set; }

    // The selected person, if there is one.
    private Person? root;
    // Whose tree is shown, selected or not.
    private int treeOf;
    // Whether there is anyone to show: not without people, or if the person in the address does not exist.
    private bool found;
    private FamilyGraphLayout layout = FamilyGraphLayout.Empty;
    private int connected;
    private int notConnected;
    private List<Person> people = [];
    // How many only came in with the family of someone who married in.
    private int inLaws;
    private Dictionary<int, Relation> relations = [];
    // The photos of each person who has some, the main one first.
    private Dictionary<int, List<PhotoInfo>> photos = [];
    // The photos of each marriage that has some.
    private Dictionary<int, List<PhotoInfo>> marriagePhotos = [];
    private List<Marriage> marriages = [];
    private Dictionary<int, Person> byId = [];
    private bool loaded;
    // What the person in the middle calls the others, by the groups they belong to; by person id.
    private Dictionary<int, string> nicknames = [];

    protected override async Task OnParametersSetAsync()
    {
        people = await People.GetAllAsync();
        marriages = await People.GetAllMarriagesAsync();
        byId = people.ToDictionary(p => p.Id);

        root = people.FirstOrDefault(p => p.Id == Id);
        treeOf = Id ?? FamilyGraph.LargestFamily(people, marriages) ?? 0;
        found = byId.ContainsKey(treeOf);
        connected = FamilyGraph.Connected(people, marriages, treeOf).Count;
        notConnected = people.Count - connected;
        inLaws = connected - FamilyGraph.WithoutInLaws(people, marriages, treeOf).Count;
        relations = root is null ? [] : Kinship.Of(people, marriages, root.Id);
        photos = await People.GetPhotosOfAllAsync();
        marriagePhotos = await People.GetPhotosOfAllMarriagesAsync();
        nicknames = root is null ? [] : await Groups.GetNicknamesUsedByAsync(root.Id);
        BuildLayout();
        loaded = true;
    }

    // The choices that apply: those that depend on the selected person do not without one, but are kept for the next.
    private FamilyPart Part => root is null ? FamilyPart.Everyone : Options.Part;

    private bool HideInLaws => root is not null && Options.HideInLaws;

    private bool ShowRelations => root is not null && Options.ShowRelations;

    private Task ChoosePartAsync(FamilyPart part)
    {
        Options.Part = part;
        // The parts with ancestors always start with both sides.
        Options.Side = AncestorSide.Both;
        return FilterChangedAsync();
    }

    private Task ChooseRelationsAsync(bool show)
    {
        Options.ShowRelations = show;
        return SaveOptionsAsync();
    }

    /// <summary>E.g. "Uncle · 3"; null for the selected person, and for everyone if nobody is selected.</summary>
    private string? RelationText(Person p) => !relations.TryGetValue(p.Id, out var relation) ? null
        : relation.Degree is int degree ? $"{relation.Text(L)} · {degree}" : relation.Text(L);

    private async Task ToggleInLaws(ChangeEventArgs e)
    {
        Options.HideInLaws = e.Value is false;
        await FilterChangedAsync();
    }

    // The slider shows the opposite of the roundness: the further right, the sharper.
    private void SharpnessMoved(ChangeEventArgs e)
    {
        Options.Roundness = FamilyViewOptions.MaxRoundness - int.Parse(e.Value!.ToString()!, CultureInfo.InvariantCulture);
        // The cards stay: the lines change their shape at once instead of fading in again.
        layout = layout.WithRoundness(Roundness);
    }

    private async Task FilterChangedAsync()
    {
        BuildLayout();
        await SaveOptionsAsync();
    }

    /// <summary>If it fails, they still apply until the page is loaded again.</summary>
    private Task SaveOptionsAsync() => JS.TryInvokeAsync("ahnenbaumSaveFamilyOptions", FamilyViewOptions.CookieName, Options.Save());

    // How many of the people shown with "Ancestors only" are no ancestors.
    private int otherSpouses;

    // Counts the layouts built; the first one is shown at once, later ones are animated.
    private int layoutVersion;

    private string FadeIn => layoutVersion > 1 ? "fade-in" : "";

    private void BuildLayout()
    {
        layoutVersion++;
        if (!found)
        {
            layout = FamilyGraphLayout.Empty;
            return;
        }

        // As wide as the longest name with its nickname or the longest small text needs, the same for all cards.
        var shown = ShownPeople(treeOf);
        var width = FamilyGraph.CardWidthFor(
            shown.Select(p => (CardName(p), photos.ContainsKey(p.Id))),
            shown.SelectMany(p => SmallNames(p).Concat(Dates(p)).Select(t => (t.Text, photos.ContainsKey(p.Id)))));
        otherSpouses = Part == FamilyPart.Ancestors && Options.ShowOtherSpouses
            ? shown.Count - FamilyGraph.OnlyAncestors(people, treeOf, Options.Side).Count
            : 0;
        layout = FamilyGraph.Build(shown, marriages, treeOf, width, Roundness, Options.Layout != TreeLayout.Normal, Options.Layout == TreeLayout.Ultracompact, people);
    }

    private double Roundness => (double)Options.Roundness / FamilyViewOptions.DefaultRoundness;

    private string CardName(Person p) => p.ShortNameWith(nicknames.GetValueOrDefault(p.Id));

    /// <summary>The least certain part of the name on the card: the main first name or the last name.</summary>
    private static Certainty CardNameLevel(Person p) => CertaintyText.Lowest(p.CertaintyOfFirstName(p.FirstNames.IndexOf(p.CallName)), p.Certainty.LastName);

    /// <summary>All first names, if there are several, and the last name at birth, if it was another one.</summary>
    private IEnumerable<(string Text, Certainty Level)> SmallNames(Person p)
    {
        if (p.FirstNames.Count > 1)
        {
            yield return (p.FirstName, CertaintyText.Lowest(p.FirstNameCertainties));
        }

        if (p.OtherBirthName is { } birthName)
        {
            yield return (L["née {0}", birthName.Name], p.Certainty.BirthName);
        }
    }

    /// <summary>Birth and death on a line each: a full date takes most of the width.</summary>
    private static IEnumerable<(string Text, Certainty Level)> Dates(Person p)
    {
        if (!string.IsNullOrWhiteSpace(p.BirthDate))
        {
            yield return ($"* {GenealogyDate.Format(p.BirthDate)}", p.Certainty.BirthDate);
        }

        if (!string.IsNullOrWhiteSpace(p.DeathDate))
        {
            yield return ($"† {GenealogyDate.Format(p.DeathDate)}", p.Certainty.DeathDate);
        }
    }

    private List<Person> ShownPeople(int rootId) =>
        Part == FamilyPart.Ancestors ? FamilyGraph.OnlyAncestors(people, rootId, Options.Side, Options.ShowOtherSpouses ? marriages : null)
        : Part == FamilyPart.Children ? FamilyGraph.OnlyChildren(people, rootId)
        : Part == FamilyPart.AncestorsAndChildren ? FamilyGraph.OnlyAncestorsAndChildren(people, rootId, Options.Side)
        : HideInLaws ? FamilyGraph.WithoutInLaws(people, marriages, rootId)
        : people;

    /// <summary>How many ancestors are shown, or why there are none.</summary>
    private string AncestorsText(int count)
    {
        var people = L.Count(count, "{0} person", "{0} people");
        return Options.Side switch
        {
            AncestorSide.Maternal => count == 0 ? L["No mother is recorded, so only this person is shown."] : L["Only the mother and her ancestors are shown: {0}.", people],
            AncestorSide.Paternal => count == 0 ? L["No father is recorded, so only this person is shown."] : L["Only the father and his ancestors are shown: {0}.", people],
            _ => count == 0 ? L["No parents are recorded, so only this person is shown."] : L["Only the ancestors are shown: {0}.", people],
        };
    }

    /// <summary>The same for the ancestors together with the children, grandchildren and so on.</summary>
    private string AncestorsAndChildrenText(int count)
    {
        var people = L.Count(count, "{0} person", "{0} people");
        return Options.Side switch
        {
            AncestorSide.Maternal => count == 0 ? L["No mother and no children are recorded, so only this person is shown."] : L["Only the mother with her ancestors and the children, grandchildren and so on are shown: {0}.", people],
            AncestorSide.Paternal => count == 0 ? L["No father and no children are recorded, so only this person is shown."] : L["Only the father with his ancestors and the children, grandchildren and so on are shown: {0}.", people],
            _ => count == 0 ? L["No parents or children are recorded, so only this person is shown."] : L["Only the ancestors and the children, grandchildren and so on are shown: {0}.", people],
        };
    }

    /// <summary>Tells the zoom what is shown and how, so that it is fitted again when that changes.</summary>
    private string Filter => Options.Layout switch { TreeLayout.Compact => "compact ", TreeLayout.Ultracompact => "ultracompact ", _ => "" } + PartShown;

    private string PartShown => Part == FamilyPart.Ancestors ? $"ancestors {Options.Side} {Options.ShowOtherSpouses}" : Part == FamilyPart.Children ? "children" : Part == FamilyPart.AncestorsAndChildren ? $"ancestors and children {Options.Side}" : HideInLaws ? "without in-laws" : "";

    private static string Num(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    private WeddingJubilee? Jubilee(Marriage m) =>
        byId.TryGetValue(m.Person1Id, out var a) && byId.TryGetValue(m.Person2Id, out var b) ? PersonHoverText.Jubilee(m, a, b) : null;

    /// <summary>What is said about the people shown below the tree, as far as it is known.</summary>
    private List<string> Statistics => [.. new[] { LongestMarriage, LongestLife(Sex.Female, "Longest life span of the women: {0}"), LongestLife(Sex.Male, "Longest life span of the men: {0}") }.OfType<string>()];

    /// <summary>
    /// The longest marriage of anyone shown, also if the view leaves out their spouse, or all of them if several were equally long; null if that is known of none.
    /// </summary>
    private string? LongestMarriage
    {
        get
        {
            var shown = layout.Cards.Select(c => c.Person.Id).ToHashSet();
            var longest = marriages.Where(m => shown.Contains(m.Person1Id) || shown.Contains(m.Person2Id))
                .GroupBy(YearsMarried, m => PersonText.Couple(byId[m.Person1Id], byId[m.Person2Id]))
                .MaxBy(g => g.Key);
            return longest is null or { Key: 0 } ? null
                : L["Longest marriage: {0} ({1})", string.Join(", ", longest), L.Count(longest.Key, "{0} year", "{0} years")].Value;
        }
    }

    /// <summary>Who of the women or men shown got oldest, or is by now, or all of them if several are equally old, the dead with a †; null if that is known of none.</summary>
    private string? LongestLife(Sex sex, string text)
    {
        var oldest = layout.Cards.Where(c => c.Person.Sex == sex).Select(c => (c.Person, Age: PersonAge.Of(c.Person, DateOnly.FromDateTime(DateTime.Today))))
            .Where(t => t.Age is not null)
            .GroupBy(t => t.Age!.Years, t => $"{t.Person.FullName}{(t.Age!.AtDeath ? " †" : "")} ({PersonHoverText.YearsText(t.Age!, L)})")
            .MaxBy(g => g.Key);
        return oldest is null ? null : L[text, string.Join(", ", oldest)].Value;
    }

    /// <summary>The picture for somebody who outlived their spouse by ten years; null for the others, and if their sex is not known.</summary>
    private string? GoldenYearsGlass(Person p) =>
        p.Sex is not (Sex.Male or Sex.Female) || !GoldenYears.Has(p, marriages, byId, DateOnly.FromDateTime(DateTime.Today)) ? null
        : p.Sex == Sex.Male ? "beer" : "spritz";

    /// <summary>In full years, as far as certain; 0 if it is not known.</summary>
    private int YearsMarried(Marriage m) =>
        WeddingJubilee.YearsMarried(m, byId[m.Person1Id], byId[m.Person2Id], DateOnly.FromDateTime(DateTime.Today)) ?? 0;

    /// <summary>The tooltip of the rings: e.g. "married 1878 in Springfield", the jubilee and the divorce, and on a line of its own how long they were married.</summary>
    private string RingText(Marriage m, WeddingJubilee? jubilee)
    {
        var text = PersonHoverText.MarriageText(m, L, jubilee);
        var years = YearsMarried(m);
        return (text.Length > 0 ? text : L["Married"].Value) + (years > 0 ? $"\n{L["Married for {0}", L.Count(years, "{0} year", "{0} years")]}" : "");
    }

    /// <summary>The form of the marriage, opened by a double click on the rings (tree-clicks.js): from the side of the selected person, if it is theirs.</summary>
    private string EditUrl(Marriage m) => $"marriage/{m.Id}/edit?personId={(m.Person2Id == root?.Id ? m.Person2Id : m.Person1Id)}";

    private static string Px(double value) => value.ToString("0.#", CultureInfo.InvariantCulture) + "px";

    private static string CssClass(Person p) => p.Sex switch
    {
        Sex.Male => "male",
        Sex.Female => "female",
        _ => "",
    };

    /// <summary>The title above the large photos: whose they are and their birth.</summary>
    private string PhotoText(List<PhotoInfo> ofPerson, Person p)
    {
        var name = p.FullNameWith(nicknames.GetValueOrDefault(p.Id));
        return string.Join('\n', new[]
        {
            ofPerson.Count > 1 ? L["Photos of {0}", name] : L["Photo of {0}", name],
            PersonHoverText.BirthText(p, L),
        }.OfType<string>());
    }

    /// <summary>The title above the photos of a couple.</summary>
    private string CoupleText(List<PhotoInfo> ofCouple, Marriage m) =>
        L[ofCouple.Count > 1 ? "Photos of {0}" : "Photo of {0}", PersonText.Couple(byId[m.Person1Id], byId[m.Person2Id])];

    /// <summary>All photos in their order with their dates, for hover-text.js.</summary>
    private static string PhotoList(List<PhotoInfo> list, bool large = false) => JsonSerializer.Serialize(
        list.Select(p => new { url = large ? p.Url : p.SmallUrl, text = PersonHoverText.PhotoDay(p) ?? "" }));
}
