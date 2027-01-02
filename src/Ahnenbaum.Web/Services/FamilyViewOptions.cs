using System.Globalization;

namespace Ahnenbaum.Web.Services;

/// <summary>Which people the family view shows.</summary>
public enum FamilyPart
{
    /// <summary>Everyone connected to the person.</summary>
    Everyone,

    /// <summary>The person with their parents, grandparents and so on.</summary>
    Ancestors,

    /// <summary>The person with their children, grandchildren and so on.</summary>
    Children,

    /// <summary>The person with all of these: parents, grandparents and so on, and children, grandchildren and so on.</summary>
    AncestorsAndChildren,
}

/// <summary>Which ancestors <see cref="FamilyPart.Ancestors"/> and <see cref="FamilyPart.AncestorsAndChildren"/> show.</summary>
public enum AncestorSide
{
    Both,

    /// <summary>Only the mother and all her ancestors.</summary>
    Maternal,

    /// <summary>Only the father and all his ancestors.</summary>
    Paternal,
}

/// <summary>How close together the family view draws the tree.</summary>
public enum TreeLayout
{
    /// <summary>A row for each generation.</summary>
    Normal,

    /// <summary>People may leave the row of their generation, so that the tree gets less wide.</summary>
    Compact,

    /// <summary>As <see cref="Compact"/>, and the cards may also move up or down on their own.</summary>
    Ultracompact,
}

/// <summary>
/// Choices in the family view and on the map. They stay while the user moves around in the app, and in a cookie also when the page is
/// loaded again, e.g. after changing the language: App.razor reads it and Routes.razor hands it over to the new page.
/// </summary>
public class FamilyViewOptions
{
    public const string CookieName = "ahnenbaum.family";

    private const string InLawsHidden = "in-laws-hidden";
    private const string RelationsShown = "relations";
    private const string GoldenYearsShown = "golden-years";
    private const string AncestorsOnly = "ancestors-only";
    private const string ChildrenOnly = "children-only";
    private const string DirectLineOnly = "direct-line-only";
    private const string MaternalOnly = "maternal-only";
    private const string PaternalOnly = "paternal-only";
    private const string OtherSpousesShown = "other-spouses";
    private const string BirthsHidden = "births-hidden";
    private const string MarriagesHidden = "marriages-hidden";
    private const string DeathsHidden = "deaths-hidden";
    private const string GenerationRows = "generation-rows";
    private const string CompactRows = "compact";
    private const string RoundnessIs = "roundness-";
    private const string LineWidthIs = "line-width-";

    /// <summary>The usual lines: curves with short straight ends.</summary>
    public const int DefaultRoundness = 100;

    /// <summary>The softest curves.</summary>
    public const int MaxRoundness = 200;

    public const int MinLineWidth = 1;
    private const int DefaultLineWidth = 5;
    public const int MaxLineWidth = 10;

    public bool HideInLaws { get; set; }

    /// <summary>Which people are shown; <see cref="HideInLaws"/> only makes a difference for <see cref="FamilyPart.Everyone"/>.</summary>
    public FamilyPart Part { get; set; }

    /// <summary>Only makes a difference for the parts with ancestors; choosing another part sets it back to both.</summary>
    public AncestorSide Side { get; set; }

    /// <summary>Only for <see cref="FamilyPart.Ancestors"/>: whether the ancestors' other spouses are shown too; kept for the next time.</summary>
    public bool ShowOtherSpouses { get; set; }

    /// <summary>Whether each card says how the person is related to the selected one.</summary>
    public bool ShowRelations { get; set; }

    /// <summary>Whether a glass marks those who outlived their spouse by ten years (<see cref="Services.GoldenYears"/>).</summary>
    public bool ShowGoldenYears { get; set; }

    public TreeLayout Layout { get; set; } = TreeLayout.Ultracompact;

    // Which places the map does not show.
    public bool HideBirths { get; set; }

    public bool HideMarriages { get; set; }

    public bool HideDeaths { get; set; }

    /// <summary>Which places the map shows.</summary>
    public IReadOnlyList<PlaceKind> MapKinds =>
    [
        .. HideBirths ? [] : new[] { PlaceKind.Birth },
        .. HideMarriages ? [] : new[] { PlaceKind.Marriage },
        .. HideDeaths ? [] : new[] { PlaceKind.Death },
    ];

    /// <summary>How round the lines between the cards are, from 0 (right angles) to <see cref="MaxRoundness"/> (the softest curves).</summary>
    public int Roundness { get; set; } = DefaultRoundness;

    /// <summary>The width of the lines to the children in pixels; those between spouses are wider in proportion (app.css).</summary>
    public int LineWidth { get; set; } = DefaultLineWidth;

    /// <summary>The choices as the value of the cookie.</summary>
    public string Save() => string.Join('.', new[]
    {
        HideInLaws ? InLawsHidden : null,
        ShowRelations ? RelationsShown : null,
        ShowGoldenYears ? GoldenYearsShown : null,
        ShowOtherSpouses ? OtherSpousesShown : null,
        Layout switch { TreeLayout.Normal => GenerationRows, TreeLayout.Compact => CompactRows, _ => null },
        HideBirths ? BirthsHidden : null,
        HideMarriages ? MarriagesHidden : null,
        HideDeaths ? DeathsHidden : null,
        Part switch { FamilyPart.Ancestors => AncestorsOnly, FamilyPart.Children => ChildrenOnly, FamilyPart.AncestorsAndChildren => DirectLineOnly, _ => null },
        Side switch { AncestorSide.Maternal => MaternalOnly, AncestorSide.Paternal => PaternalOnly, _ => null },
        Roundness != DefaultRoundness ? string.Create(CultureInfo.InvariantCulture, $"{RoundnessIs}{Roundness}") : null,
        LineWidth != DefaultLineWidth ? string.Create(CultureInfo.InvariantCulture, $"{LineWidthIs}{LineWidth}") : null,
    }.OfType<string>());

    /// <summary>Takes over the value of the cookie. Without one, or for unknown words in it, everything is as at the start.</summary>
    public void Load(string? cookie)
    {
        var words = (cookie ?? "").Split('.');
        HideInLaws = words.Contains(InLawsHidden);
        ShowRelations = words.Contains(RelationsShown);
        ShowGoldenYears = words.Contains(GoldenYearsShown);
        ShowOtherSpouses = words.Contains(OtherSpousesShown);
        Layout = words.Contains(GenerationRows) ? TreeLayout.Normal
            : words.Contains(CompactRows) ? TreeLayout.Compact
            : TreeLayout.Ultracompact;
        HideBirths = words.Contains(BirthsHidden);
        HideMarriages = words.Contains(MarriagesHidden);
        HideDeaths = words.Contains(DeathsHidden);
        Part = words.Contains(AncestorsOnly) ? FamilyPart.Ancestors
            : words.Contains(ChildrenOnly) ? FamilyPart.Children
            : words.Contains(DirectLineOnly) ? FamilyPart.AncestorsAndChildren
            : FamilyPart.Everyone;
        Side = words.Contains(MaternalOnly) ? AncestorSide.Maternal
            : words.Contains(PaternalOnly) ? AncestorSide.Paternal
            : AncestorSide.Both;
        Roundness = Math.Min(Number(words, RoundnessIs) ?? DefaultRoundness, MaxRoundness);
        LineWidth = Math.Clamp(Number(words, LineWidthIs) ?? DefaultLineWidth, MinLineWidth, MaxLineWidth);
    }

    /// <summary>The number after <paramref name="name"/> in one of the words; null if there is none.</summary>
    private static int? Number(string[] words, string name) =>
        int.TryParse(Array.Find(words, w => w.StartsWith(name, StringComparison.Ordinal))?[name.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
}
