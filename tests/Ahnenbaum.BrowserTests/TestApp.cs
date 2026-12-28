using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Ahnenbaum.BrowserTests;

/// <summary>
/// The app, started on a free port with a database and backup folder in a temporary directory,
/// so that neither real data nor a running instance is touched. Stopped and removed again when disposed.
/// </summary>
public sealed class TestApp : IAsyncDisposable
{
    // Several apps start at the same time: none may get the port of another that is not listening yet.
    private static readonly ConcurrentDictionary<int, bool> UsedPorts = new();

    private readonly Process process;
    private readonly FakeMapService map;

    private TestApp(Process process, FakeMapService map, string directory, Uri url)
    {
        this.map = map;
        this.process = process;
        Directory = directory;
        Url = url;
    }

    /// <summary>Where the database, the backups and the test photos are.</summary>
    public string Directory { get; }

    public Uri Url { get; }

    public static async Task<TestApp> StartAsync()
    {
        var root = RepositoryRoot();
        var directory = Path.Combine(Path.GetTempPath(), $"ahnenbaum-browser-{Guid.NewGuid():N}");
        System.IO.Directory.CreateDirectory(Path.Combine(directory, "onedrive"));
        var url = new Uri($"http://localhost:{FreePort()}/");

        // Never the real one: tests must not ask OpenStreetMap for anything.
        var map = new FakeMapService(new Uri($"http://localhost:{FreePort()}/"));
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[]
        {
            "run", "--project", Path.Combine("src", "Ahnenbaum.Web"), "--launch-profile", "http", "--no-build", "--",
            "--urls", url.ToString().TrimEnd('/'),
            $"--Database:Path={Path.Combine(directory, "test.abdb")}",
            $"--Backup:OneDrivePath={Path.Combine(directory, "onedrive")}",
            $"--Map:SearchUrl={map.Url}search",
            $"--Map:TileUrl={map.Url}{{z}}/{{x}}/{{y}}.png",
        })
        {
            start.ArgumentList.Add(argument);
        }

        var process = Process.Start(start) ?? throw new InvalidOperationException("The app could not be started.");
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var app = new TestApp(process, map, directory, url);
        await app.WaitUntilUpAsync();
        return app;
    }

    public async ValueTask DisposeAsync()
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
        }

        process.Dispose();
        map.Dispose();
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
            // Still locked for a moment; it is only a temporary folder.
        }
    }

    private async Task WaitUntilUpAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        for (var i = 0; i < 60; i++)
        {
            if (process.HasExited)
            {
                throw new InvalidOperationException("The app stopped at once. Was it built (dotnet build)?");
            }

            try
            {
                using var response = await client.GetAsync(Url);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                // Not listening yet.
            }

            await Task.Delay(1000);
        }

        throw new TimeoutException($"The app did not answer at {Url}.");
    }

    private static int FreePort()
    {
        while (true)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            if (UsedPorts.TryAdd(port, true))
            {
                return port;
            }
        }
    }

    public static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Ahnenbaum.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Ahnenbaum.slnx not found above the test program.");
    }
}
