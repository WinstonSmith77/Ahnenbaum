namespace Ahnenbaum.Web.Services;

/// <summary>
/// The look of the UI: the usual one or "gothic" (wwwroot/gothic.css). It is an attribute of &lt;html&gt;, which ui-style.js changes
/// without loading the page again, and a cookie: App.razor reads it, and Routes.razor hands it over for the menu in the title bar.
/// </summary>
public class UiStyle
{
    public const string CookieName = "ahnenbaum.style";
    public const string Modern = "modern";
    public const string Gothic = "gothic";

    public string Current { get; set; } = Modern;

    /// <summary>The style named in the cookie; without one, or for an unknown name, the usual one.</summary>
    public static string FromCookie(string? cookie) => cookie == Gothic ? Gothic : Modern;
}
