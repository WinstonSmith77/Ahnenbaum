namespace Ahnenbaum.Web.Services;

/// <summary>
/// Whether the start page still has to ask where the data comes from: a backup or a new, empty database.
/// It asks when the folder of the database was missing or empty as the app started, until that is answered or the app ends.
/// </summary>
public class FirstStart(string folder, bool isNew)
{
    /// <summary>Files that Finder and Explorer create by themselves.</summary>
    private static readonly string[] IgnoredFiles = [".DS_Store", "desktop.ini", "Thumbs.db"];

    /// <summary>Looks at the folder, so call it before anything is created there.</summary>
    public static FirstStart Of(string folder) => new(folder, !Directory.Exists(folder)
        || Directory.EnumerateFileSystemEntries(folder).All(e => IgnoredFiles.Contains(Path.GetFileName(e), StringComparer.OrdinalIgnoreCase)));

    /// <summary>The folder of the database.</summary>
    public string Folder { get; } = folder;

    public bool IsAsking { get; private set; } = isNew;

    public void Answered() => IsAsking = false;
}
