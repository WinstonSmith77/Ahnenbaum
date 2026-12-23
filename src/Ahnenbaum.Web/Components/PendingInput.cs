namespace Ahnenbaum.Web.Components;

/// <summary>
/// Collects which inline forms inside a page form (such as "+ New person…") hold typed input that was not added yet,
/// so that the page can ask before it is left. Handed down as a cascading value.
/// </summary>
public sealed class PendingInput
{
    private readonly HashSet<object> owners = [];

    /// <summary>Raised when <see cref="Any"/> may have changed.</summary>
    public event Action? Changed;

    public bool Any => owners.Count > 0;

    public void Set(object owner, bool hasInput)
    {
        if (hasInput ? owners.Add(owner) : owners.Remove(owner))
        {
            Changed?.Invoke();
        }
    }
}
