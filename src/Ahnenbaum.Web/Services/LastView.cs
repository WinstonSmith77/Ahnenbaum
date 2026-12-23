namespace Ahnenbaum.Web.Services;

/// <summary>
/// The page last looked at that is not a form, so that a form can return to where it was opened: the family tree,
/// the page of a person or the list. Kept up to date by MainLayout.razor; unknown after the page is loaded anew.
/// </summary>
public class LastView
{
    private string? url;

    /// <summary>Whether the address (relative to the start page) is a form, or a page that works like one.</summary>
    public static bool IsForm(string url) => Path(url)[^1] is "edit" or "new" or "import" or "restore";

    /// <summary>Called with the relative address of every page opened.</summary>
    public void Visit(string opened)
    {
        if (!IsForm(opened))
        {
            url = opened;
        }
    }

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
