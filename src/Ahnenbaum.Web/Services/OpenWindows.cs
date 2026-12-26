using System.Diagnostics;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Ahnenbaum.Web.Services;

/// <summary>Counts the browser windows connected to the app, so that the desktop version knows when the last one is closed.</summary>
public sealed class OpenWindows(ILogger<OpenWindows> logger) : CircuitHandler
{
    private readonly Lock gate = new();
    private readonly HashSet<string> connected = [];
    private readonly Stopwatch quiet = Stopwatch.StartNew();
    private bool everOpened;

    /// <summary>Whether a window is open now, whether there ever was one, and for how long there has been none.</summary>
    public (bool Open, bool EverOpened, TimeSpan Quiet) State
    {
        get
        {
            lock (gate)
            {
                return (connected.Count > 0, everOpened, connected.Count > 0 ? TimeSpan.Zero : quiet.Elapsed);
            }
        }
    }

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            connected.Add(circuit.Id);
            everOpened = true;
        }

        logger.LogInformation("Window connected.");
        return Task.CompletedTask;
    }

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            if (connected.Remove(circuit.Id) && connected.Count == 0)
            {
                quiet.Restart();
            }
        }

        return Task.CompletedTask;
    }
}
