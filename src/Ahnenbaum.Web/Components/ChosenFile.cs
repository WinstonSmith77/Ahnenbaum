using Microsoft.JSInterop;

namespace Ahnenbaum.Web.Components;

/// <summary>Reading files that were chosen in the browser.</summary>
public static class ChosenFile
{
    /// <summary>
    /// Whether the exception only means that the browser could not read or send the file, e.g. because it was deleted after it was chosen
    /// or is only in the cloud. Not caught, it would end the page with everything typed in it.
    /// </summary>
    public static bool IsUnreadable(Exception e) =>
        e is IOException or JSException or InvalidOperationException or TimeoutException or OperationCanceledException;
}
