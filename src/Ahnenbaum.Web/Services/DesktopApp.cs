using System.Diagnostics;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// The standalone version made by /deploy: shows the app in a window of its own (Edge or Chrome without tabs and address bar)
/// and ends it when that window is closed. Without these browsers it opens in the default one.
/// </summary>
public sealed class DesktopApp(
    DesktopFolder folder, OpenWindows windows, IServer server, IHostApplicationLifetime lifetime, IConfiguration configuration) : BackgroundService
{
    /// <summary>Set by the build with <c>-p:DesktopApp=true</c>.</summary>
    public static bool IsEnabled => AppContext.TryGetSwitch("Ahnenbaum.Desktop", out var enabled) && enabled;

    /// <summary>Whether another program (the Electron one in the folder <c>electron</c>) started this one and shows the window.</summary>
    public static bool HasShell(IConfiguration configuration) => configuration.GetValue<bool>("Desktop:Shell");

    /// <summary>Tells that program the address; it looks for this line in the output.</summary>
    public static void TellShell(string url) => Console.WriteLine($"Ahnenbaum address: {url}");

    /// <summary>
    /// Whether the last window is closed. A short time without a connection is normal: a reload, e.g. for another language, connects anew.
    /// On macOS the browser keeps running without windows, so there only the missing connection tells.
    /// </summary>
    public static bool IsClosed((bool Open, bool EverOpened, TimeSpan Quiet) state, bool browserEnded, bool browserEndsWithWindow) =>
        !state.Open && (state, browserEnded, browserEndsWithWindow) switch
        {
            // Nothing was shown yet: a slow start, or the browser could not reach the app.
            ({ EverOpened: false }, _, _) => state.Quiet > TimeSpan.FromMinutes(2),
            (_, true, _) => state.Quiet > TimeSpan.FromSeconds(5),
            (_, _, true) => false,
            _ => state.Quiet > TimeSpan.FromSeconds(20),
        };

    /// <summary>Opens a window; null if it is in the default browser, whose end cannot be noticed.</summary>
    public static Process? OpenWindow(string url, DesktopFolder folder, string? moreArguments)
    {
        var browser = FindBrowser();
        if (browser is null)
        {
            using var _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return null;
        }

        // The profile of its own makes this a separate browser process, which ends with the window (except on macOS).
        var start = new ProcessStartInfo(browser)
        {
            ArgumentList =
            {
                $"--app={url}", $"--user-data-dir={folder.BrowserProfile}",
                "--no-first-run", "--no-default-browser-check", "--disable-background-mode", "--hide-crash-restore-bubble",
            },
        };
        foreach (var argument in (moreArguments ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            start.ArgumentList.Add(argument);
        }

        return Process.Start(start);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource();
        await using var registration = lifetime.ApplicationStarted.Register(started.SetResult);
        await started.Task.WaitAsync(stoppingToken);

        var url = server.Features.Get<IServerAddressesFeature>()!.Addresses.First();
        folder.WriteUrl(url);
        if (HasShell(configuration))
        {
            TellShell(url);
            // The input ends with the program that started this one, even if that crashed.
            await Task.Run(() => Console.OpenStandardInput().CopyTo(Stream.Null), stoppingToken).WaitAsync(stoppingToken);
            lifetime.StopApplication();
            return;
        }

        using var browser = OpenWindow(url, folder, configuration["Desktop:BrowserArguments"]);
        var endsWithWindow = browser is not null && !OperatingSystem.IsMacOS();
        try
        {
            while (!IsClosed(windows.State, browser?.HasExited == true, endsWithWindow))
            {
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
        }
        finally
        {
            if (browser?.HasExited == false)
            {
                browser.Kill();
            }
        }

        lifetime.StopApplication();
    }

    private static string? FindBrowser()
    {
        string[] folders;
        string[] browsers;
        if (OperatingSystem.IsWindows())
        {
            folders =
            [
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            ];
            browsers = ["Microsoft/Edge/Application/msedge.exe", "Google/Chrome/Application/chrome.exe"];
        }
        else if (OperatingSystem.IsMacOS())
        {
            folders = ["/Applications", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications")];
            browsers = ["Google Chrome.app/Contents/MacOS/Google Chrome", "Microsoft Edge.app/Contents/MacOS/Microsoft Edge"];
        }
        else
        {
            return null;
        }

        return browsers.SelectMany(b => folders.Select(f => Path.Combine(f, b))).FirstOrDefault(File.Exists);
    }
}
