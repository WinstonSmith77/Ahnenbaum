using Microsoft.Data.Sqlite;

namespace Ahnenbaum.Web.Data;

/// <summary>The name of the database file, how it is opened, and taking over files with the extension used before.</summary>
public static class DatabaseFile
{
    public const string Name = "ahnenbaum.abdb";

    /// <summary>What the file was called in versions before 1.0.43, also inside their backups.</summary>
    public const string OldName = "ahnenbaum.db";

    /// <summary>
    /// How to open the database file. Always use this instead of putting the path into a text:
    /// the name of a folder may contain signs with a meaning there, such as a semicolon.
    /// </summary>
    public static string ConnectionString(string path, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate, bool pooling = false, int timeout = 30) =>
        new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = pooling, DefaultTimeout = timeout }.ToString();

    /// <summary>
    /// Renames e.g. "ahnenbaum.db" to "ahnenbaum.abdb" when only the old file exists. Returns whether it did.
    /// Fails without changing anything while another program, such as an older version of the app, has the file open
    /// for longer than <paramref name="timeout"/> seconds.
    /// </summary>
    public static bool AdoptOldExtension(string path, int timeout = 5)
    {
        var oldPath = Path.ChangeExtension(path, Path.GetExtension(OldName));
        if (Path.GetExtension(path) != Path.GetExtension(Name) || File.Exists(path) || !File.Exists(oldPath))
        {
            return false;
        }

        // Leaving WAL mode writes everything into the main file, removes the -wal and -shm files, and needs the file for itself.
        SetJournalMode(oldPath, "delete", timeout);
        File.Move(oldPath, path);
        SetJournalMode(path, "wal", timeout);
        return true;
    }

    private static void SetJournalMode(string path, string mode, int timeout)
    {
        using var connection = new SqliteConnection(ConnectionString(path, SqliteOpenMode.ReadWrite, timeout: timeout));
        connection.Open();
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Only the two constants above are passed.
        command.CommandText = $"PRAGMA journal_mode = '{mode}'";
#pragma warning restore CA2100
        if (command.ExecuteScalar() as string != mode)
        {
            throw new IOException($"The database {path} is in use by another program. Please close it and start again.");
        }
    }
}
