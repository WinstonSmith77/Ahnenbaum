using System.Diagnostics;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// What the desktop version keeps for itself, apart from the family data: the address of the running app.
/// Whoever holds <c>running.lock</c> open is the running app; a second start finds it locked and only passes on the address in <c>running.txt</c>.
/// These are two files because macOS only knows locks that keep out everyone, also those who just want to read the address.
/// </summary>
public sealed class DesktopFolder : IDisposable
{
    private readonly string path;
    private readonly FileStream? runningLock;
    private readonly FileStream? running;

    public DesktopFolder(string path)
    {
        this.path = Directory.CreateDirectory(path).FullName;
        try
        {
            runningLock = new FileStream(Path.Combine(path, "running.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        }
        catch (IOException)
        {
            return;
        }

        running = new FileStream(RunningFile, FileMode.Create, FileAccess.Write, FileShare.Read);
    }

    /// <summary>In the folder for local data of apps: %LocalAppData% or ~/Library/Application Support.</summary>
    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ahnenbaum");

    public bool IsFirst => runningLock is not null;

    private string RunningFile => Path.Combine(path, "running.txt");

    public void WriteUrl(string url)
    {
        running!.Write(System.Text.Encoding.UTF8.GetBytes(url));
        running.Flush();
    }

    /// <summary>The address of the app that is already running; null if it does not start up in time.</summary>
    public async Task<string?> ReadUrlAsync(TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        do
        {
            // The app that has only just started may not have made the file yet.
            if (File.Exists(RunningFile))
            {
                await using var file = new FileStream(RunningFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(file);
                var url = await reader.ReadToEndAsync();
                if (url.Length > 0)
                {
                    return url;
                }
            }

            await Task.Delay(200);
        }
        while (watch.Elapsed < timeout);
        return null;
    }

    /// <summary>There is no console to show why the app could not start, so the reason goes to a file, which is opened.</summary>
    public void ReportFailure(object error)
    {
        var file = Path.Combine(path, "error.txt");
        File.WriteAllText(file, $"Ahnenbaum {AppVersion.Current}, {DateTime.Now:yyyy-MM-dd HH:mm}{Environment.NewLine}{error}");
        using var _ = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
    }

    public void Dispose()
    {
        running?.Dispose();
        runningLock?.Dispose();
    }
}
