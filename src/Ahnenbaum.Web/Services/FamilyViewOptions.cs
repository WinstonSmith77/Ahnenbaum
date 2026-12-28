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
}

/// <summary>
/// Choices in the family view. They stay while the user moves around in the app, and in a cookie also when the page is
/// loaded again, e.g. after changing the language: App.razor reads it and Routes.razor hands it over to the new page.
/// </summary>
public class FamilyViewOptions
{
    public const string CookieName = "ahnenbaum.family";

    private const string InLawsHidden = "in-laws-hidden";
    private const string RelationsShown = "relations";
    private const string AncestorsOnly = "ancestors-only";
    private const string ChildrenOnly = "children-only";

    public bool HideInLaws { get; set; }

    /// <summary>Which people are shown; <see cref="HideInLaws"/> only makes a difference for <see cref="FamilyPart.Everyone"/>.</summary>
    public FamilyPart Part { get; set; }

    /// <summary>Whether each card says how the person is related to the selected one.</summary>
    public bool ShowRelations { get; set; }

    /// <summary>The choices as the value of the cookie.</summary>
    public string Save() => string.Join('.', new[]
    {
        HideInLaws ? InLawsHidden : null,
        ShowRelations ? RelationsShown : null,
        Part switch { FamilyPart.Ancestors => AncestorsOnly, FamilyPart.Children => ChildrenOnly, _ => null },
    }.OfType<string>());

    /// <summary>Takes over the value of the cookie. Without one, or for unknown words in it, nothing is switched on.</summary>
    public void Load(string? cookie)
    {
        var words = (cookie ?? "").Split('.');
        HideInLaws = words.Contains(InLawsHidden);
        ShowRelations = words.Contains(RelationsShown);
        Part = words.Contains(AncestorsOnly) ? FamilyPart.Ancestors
            : words.Contains(ChildrenOnly) ? FamilyPart.Children
            : FamilyPart.Everyone;
    }
}
