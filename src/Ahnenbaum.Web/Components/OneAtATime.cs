namespace Ahnenbaum.Web.Components;

/// <summary>
/// Runs an action only if it is not running already. For Save: pressed again while it is still saving, e.g. by a double click,
/// it would save everything once more, as a second step for undo.
/// </summary>
public sealed class OneAtATime
{
    private bool running;

    public async Task RunAsync(Func<Task> action)
    {
        if (running)
        {
            return;
        }

        running = true;
        try
        {
            await action();
        }
        finally
        {
            running = false;
        }
    }
}
