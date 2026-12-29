namespace Ahnenbaum.Web.Services;

/// <summary>
/// The look of the UI: the usual one, "gothic" (wwwroot/gothic.css) or "rainbow" (wwwroot/rainbow.css). It is an attribute of &lt;html&gt;, which ui-style.js changes
/// without loading the page again, and a cookie: App.razor reads it, and Routes.razor hands it over for the menu in the title bar.
/// </summary>
public class UiStyle
{
    public const string CookieName = "ahnenbaum.style";
    public const string Standard = "standard";
    public const string Gothic = "gothic";
    public const string Rainbow = "rainbow";

    public string Current { get; set; } = Standard;

    /// <summary>The style named in the cookie; without one, or for an unknown name, the usual one.</summary>
    public static string FromCookie(string? cookie) => cookie is Gothic or Rainbow ? cookie : Standard;
}
