using Microsoft.Data.Sqlite;

namespace Ahnenbaum.Web.Data;

/// <summary>The name of the database file, and taking over files with the extension used before.</summary>
public static class DatabaseFile
{
    public const string Name = "ahnenbaum.abdb";

    /// <summary>What the file was called in versions before 1.0.43, also inside their backups.</summary>
    public const string OldName = "ahnenbaum.db";

    /// <summary>
    /// Renames e.g. "ahnenbaum.db" to "ahnenbaum.abdb" when only the old file exists. Returns whether it did.
    /// Fails without changing anything while another program, such as an older version of the app, has the file open.
    /// </summary>
    public static bool AdoptOldExtension(string path)
    {
        var oldPath = Path.ChangeExtension(path, Path.GetExtension(OldName));
        if (Path.GetExtension(path) != Path.GetExtension(Name) || File.Exists(path) || !File.Exists(oldPath))
        {
            return false;
        }

        // Leaving WAL mode writes everything into the main file, removes the -wal and -shm files, and needs the file for itself.
        SetJournalMode(oldPath, "delete");
        File.Move(oldPath, path);
        SetJournalMode(path, "wal");
        return true;
    }

    private static void SetJournalMode(string path, string mode)
    {
        using var connection = new SqliteConnection($"Data Source={path};Mode=ReadWrite;Pooling=False;Default Timeout=5");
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
