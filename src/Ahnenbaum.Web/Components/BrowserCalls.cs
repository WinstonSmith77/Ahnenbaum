using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Ahnenbaum.Web.Components;

/// <summary>Calls to the browser that the page can do without: when they fail, mostly because it is closing or lost its connection, nothing happens.</summary>
public static class BrowserCalls
{
    public static async Task TryInvokeAsync(this IJSRuntime js, string function, params object?[] arguments)
    {
        try
        {
            await js.InvokeVoidAsync(function, arguments);
        }
        catch (Exception e) when (IsHarmless(e))
        {
            // See above.
        }
    }

    public static async Task TryFocusAsync(this ElementReference element)
    {
        try
        {
            await element.FocusAsync();
        }
        catch (Exception e) when (IsHarmless(e))
        {
            // The field can be gone already.
        }
    }

    private static bool IsHarmless(Exception e) => e is JSException or JSDisconnectedException or OperationCanceledException or ObjectDisposedException;
}
