namespace Ahnenbaum.Web.Data;

/// <summary>
/// The description of the database format (DatabaseDescription.md, embedded in the app), for people and AI assistants who read
/// the database without the app. It lies next to the database, e.g. "ahnenbaum.abdb.md", and in the backups.
/// </summary>
public static class DatabaseDescription
{
    public static string Text { get; } = Read();

    /// <summary>The name of the description of a database file: "ahnenbaum.abdb.md" for "ahnenbaum.abdb".</summary>
    public static string FileNameFor(string databaseName) => databaseName + ".md";

    /// <summary>Writes the description next to the database, unless the same text is there already. Returns whether it wrote.</summary>
    public static bool WriteNextTo(string databasePath)
    {
        var path = FileNameFor(databasePath);
        if (File.Exists(path) && File.ReadAllText(path) == Text)
        {
            return false;
        }

        File.WriteAllText(path, Text);
        return true;
    }

    private static string Read()
    {
        using var stream = typeof(DatabaseDescription).Assembly.GetManifestResourceStream("DatabaseDescription.md")
            ?? throw new InvalidOperationException("The description of the database is missing in the app.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
