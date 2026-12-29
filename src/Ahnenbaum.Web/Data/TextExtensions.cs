namespace Ahnenbaum.Web.Data;

internal static class TextExtensions
{
    /// <summary>The text as it is stored: trimmed, and null instead of an empty one.</summary>
    public static string? NullIfBlank(this string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
