using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Ahnenbaum.BrowserTests;

/// <summary>
/// The app, started on a free port with a database and backup folder in a temporary directory,
/// so that neither real data nor a running instance is touched. Stopped and removed again when disposed,
/// also when the tests are interrupted (<see cref="CleanUpWhenInterrupted"/>); what a killed run left behind is removed by the next one
/// (<see cref="RemoveAbandoned"/>). Chrome needs no such care: Playwright ends it together with this program.
/// </summary>
public sealed class TestApp : IAsyncDisposable
{
    // Several apps start at the same time: none may get the port of another that is not listening yet.
    private static readonly ConcurrentDictionary<int, bool> UsedPorts = new();

    private const string FolderPrefix = "ahnenbaum-browser-";

    /// <summary>In the folder of each app: the processes of the tests and of the app, each with its start time, as ids are used again.</summary>
    private const string ProcessesFile = "processes.txt";

    private static readonly ConcurrentDictionary<TestApp, bool> Running = new();

    private readonly Process process;
    private readonly FakeMapService map;
    private readonly ConcurrentQueue<string> log = new();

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

    /// <summary>
    /// The errors the app logged so far, each with the lines below it. Nothing on the page may show them: an exception in an event handler,
    /// for example, only ends the connection of a page that is left right afterwards.
    /// </summary>
    public IReadOnlyList<string> Errors()
    {
        var errors = new List<string>();
        var inError = false;
        foreach (var line in log)
        {
            // A message starts with its level at the beginning of the line, its other lines are indented.
            if (line.Length > 0 && line[0] != ' ')
            {
                inError = line.StartsWith("fail:", StringComparison.Ordinal) || line.StartsWith("crit:", StringComparison.Ordinal)
                    || line.StartsWith("Unhandled exception", StringComparison.Ordinal);
                if (inError)
                {
                    errors.Add(line);
                }
            }
            else if (inError)
            {
                errors[^1] += "\n" + line;
            }
        }

        return errors;
    }

    /// <param name="database">The path of the database in the temporary directory.</param>
    /// <param name="razorHelper">Whether tooltips name the .razor files.</param>
    public static async Task<TestApp> StartAsync(string database = "test.abdb", bool razorHelper = false)
    {
        var root = RepositoryRoot();
        var directory = Path.Combine(Path.GetTempPath(), $"{FolderPrefix}{Guid.NewGuid():N}");
        System.IO.Directory.CreateDirectory(Path.Combine(directory, "onedrive"));
        var url = new Uri($"http://localhost:{FreePort()}/");

        // Never the real one: tests must not ask OpenStreetMap for anything.
        var map = new FakeMapService(new Uri($"http://localhost:{FreePort()}/"));
        // As "dotnet run --no-build" with the launch profile "http" does, which would take several seconds of processor time more for each app.
        var project = Path.Combine(root, "src", "Ahnenbaum.Web");
        // The folder is named after the version of .NET, the same as that of this program.
        var framework = Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = project,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[]
        {
            Path.Combine(project, "bin", "Debug", framework, "Ahnenbaum.Web.dll"),
            "--urls", url.ToString().TrimEnd('/'),
            // Off unless asked for, as it changes the tooltips that the checks and pictures rely on.
            $"--razorHelper={razorHelper}",
            $"--Database:Path={Path.Combine(directory, database)}",
            $"--Backup:OneDrivePath={Path.Combine(directory, "onedrive")}",
            $"--Map:SearchUrl={map.Url}search",
            $"--Map:TileUrl={map.Url}{{z}}/{{x}}/{{y}}.png",
        })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        // Many apps run at the same time, each for a short while only: less memory and less work for the compiler at run time.
        start.Environment["DOTNET_gcServer"] = "0";
        start.Environment["DOTNET_TieredPGO"] = "0";

        var process = Process.Start(start) ?? throw new InvalidOperationException("The app could not be started.");
        var app = new TestApp(process, map, directory, url);
        process.OutputDataReceived += app.Log;
        process.ErrorDataReceived += app.Log;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        Running[app] = true;
        using (var self = Process.GetCurrentProcess())
        {
            await File.WriteAllLinesAsync(Path.Combine(directory, ProcessesFile), [Describe(self), Describe(process)]);
        }

        try
        {
            await app.WaitUntilUpAsync();
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        return app;
    }

    public ValueTask DisposeAsync()
    {
        // Once only, also if the tests are interrupted meanwhile.
        if (Running.TryRemove(this, out _))
        {
            Stop(process);
            process.Dispose();
            map.Dispose();
            Delete(Directory);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Stops all apps when the tests are ended by Ctrl+C or from outside. Keep the result until the end of the program.</summary>
    public static IDisposable[] CleanUpWhenInterrupted() =>
        [.. new[] { PosixSignal.SIGINT, PosixSignal.SIGTERM, PosixSignal.SIGHUP }.Select(signal => PosixSignalRegistration.Create(signal, context =>
        {
            context.Cancel = true;
            foreach (var app in Running.Keys)
            {
                Stop(app.process);
                Delete(app.Directory);
            }

            Environment.Exit(130);
        }))];

    /// <summary>Stops the apps and deletes the folders of earlier test runs that were killed. Runs still going on are left alone.</summary>
    public static void RemoveAbandoned()
    {
        foreach (var folder in System.IO.Directory.GetDirectories(Path.GetTempPath(), FolderPrefix + "*"))
        {
            var file = Path.Combine(folder, ProcessesFile);
            if (!File.Exists(file) || File.ReadAllLines(file) is not [var tests, var app])
            {
                continue;
            }

            using var owner = Find(tests);
            if (owner is not null)
            {
                continue;
            }

            using (var abandoned = Find(app))
            {
                if (abandoned is not null)
                {
                    Stop(abandoned);
                }
            }

            Delete(folder);
            Console.WriteLine($"Removed what an interrupted test run left behind in {folder}.");
        }
    }

    private static string Describe(Process process) =>
        string.Create(CultureInfo.InvariantCulture, $"{process.Id} {process.StartTime.ToUniversalTime().Ticks}");

    /// <summary>The process written by <see cref="Describe"/>, or null if it has ended.</summary>
    private static Process? Find(string description)
    {
        var parts = description.Split(' ');
        Process? process = null;
        try
        {
            process = Process.GetProcessById(int.Parse(parts[0], CultureInfo.InvariantCulture));
            var started = new DateTime(long.Parse(parts[1], CultureInfo.InvariantCulture), DateTimeKind.Utc);
            if ((process.StartTime.ToUniversalTime() - started).Duration() < TimeSpan.FromSeconds(2))
            {
                return process;
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Ended, or the id belongs to a process of someone else now.
        }

        process?.Dispose();
        return null;
    }

    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException)
        {
            // Ended already.
        }
    }

    private static void Delete(string folder)
    {
        // The files stay locked for a moment after the app was stopped.
        for (var attempt = 0; attempt < 20 && System.IO.Directory.Exists(folder); attempt++)
        {
            try
            {
                System.IO.Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    private void Log(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is { } line)
        {
            log.Enqueue(line);
        }
    }

    private async Task WaitUntilUpAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(60))
        {
            if (process.HasExited)
            {
                throw new InvalidOperationException($"The app stopped at once. Was it built (dotnet build)?\n{string.Join('\n', log)}");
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

            await Task.Delay(200);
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
