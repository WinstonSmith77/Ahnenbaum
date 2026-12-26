using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// The desktop version: the Electron program in the folder <c>electron</c> starts this one, shows it in its window
/// and closes its input to end it.
/// </summary>
public sealed class DesktopApp(DesktopFolder folder, IServer server, IHostApplicationLifetime lifetime) : BackgroundService
{
    /// <summary>Set by the build with <c>-p:DesktopApp=true</c>.</summary>
    public static bool IsEnabled => AppContext.TryGetSwitch("Ahnenbaum.Desktop", out var enabled) && enabled;

    /// <summary>Tells Electron the address; it looks for this line in the output.</summary>
    public static void TellAddress(string url) => Console.WriteLine($"Ahnenbaum address: {url}");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource();
        await using var registration = lifetime.ApplicationStarted.Register(started.SetResult);
        await started.Task.WaitAsync(stoppingToken);

        var url = server.Features.Get<IServerAddressesFeature>()!.Addresses.First();
        folder.WriteUrl(url);
        TellAddress(url);
        // The input ends with Electron, even if that crashed.
        await Task.Run(() => Console.OpenStandardInput().CopyTo(Stream.Null), stoppingToken).WaitAsync(stoppingToken);
        lifetime.StopApplication();
    }
}
