namespace Ahnenbaum.Web.Services;

/// <summary>Choices in the family view that stay while the user moves around in the app, until the page is reloaded.</summary>
public class FamilyViewOptions
{
    public bool HideInLaws { get; set; }

    /// <summary>Whether each card says how the person is related to the selected one.</summary>
    public bool ShowRelations { get; set; }
}
