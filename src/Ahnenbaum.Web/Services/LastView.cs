namespace Ahnenbaum.Web.Services;

/// <summary>
/// The page last looked at that is not a form, so that a form can return to where it was opened: the family tree,
/// the page of a person or the list. Kept up to date by MainLayout.razor; unknown after the page is loaded anew.
/// </summary>
public class LastView
{
    private string? url;

    // The person selected in the family tree when it was looked at last; null for nobody.
    private int? selected;

    /// <summary>Whether the address (relative to the start page) is a form, or a page that works like one.</summary>
    public static bool IsForm(string url) => Path(url)[^1] is "edit" or "new" or "import" or "restore";

    /// <summary>Called with the relative address of every page opened.</summary>
    public void Visit(string opened)
    {
        if (!IsForm(opened))
        {
            url = opened;
        }

        if (Path(opened) is ["family", .. var rest])
        {
            selected = rest is [var id] && int.TryParse(id, out var personId) ? personId : null;
        }
    }

    /// <summary>
    /// The family tree looked at last, with the person selected there: where the map returns to. With nobody selected if that person
    /// is not among <paramref name="people"/> (their ids) any more, e.g. deleted, or added and undone.
    /// </summary>
    public string TreeAmong(IEnumerable<int> people) => selected is int id && people.Contains(id) ? $"family/{id}" : "family";

    /// <summary>Called when all data was replaced: an id from before can belong to someone else now.</summary>
    public void Forget() => (url, selected) = (null, null);

    /// <summary>Where to return to, or <paramref name="fallback"/> if that is not known.</summary>
    public string Or(string fallback) => url ?? fallback;

    /// <summary>Where to return to after deleting a person: not to their own page or tree.</summary>
    public string AfterDeleting(int personId) => Path(url ?? "") switch
    {
        ["family", var id] when id == $"{personId}" => "family",
        ["person", var id] when id == $"{personId}" => "",
        _ => url ?? "",
    };

    private static string[] Path(string url) => url.Split('?', '#')[0].Split('/');
}
