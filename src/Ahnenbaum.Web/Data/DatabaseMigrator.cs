using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ahnenbaum.Web.Data;

/// <summary>Brings a database up to the current schema, including databases from before migrations existed.</summary>
public static class DatabaseMigrator
{
    /// <summary>Returns how many dates were converted to the stored date format (see <see cref="NormalizeDates"/>).</summary>
    public static int Migrate(FamilyTreeDbContext db)
    {
        AdoptDatabaseWithoutHistory(db);
        if (db.Database.GetAppliedMigrations().Except(db.Database.GetMigrations()).Any())
        {
            // This app does not know what the newer one stores, and could lose or damage it.
            throw new InvalidOperationException("The database was used with a newer version of Ahnenbaum. Please update the app first. Nothing was changed.");
        }

        BackUpBeforeMigrating(db);
        var photosMoved = WritePhotosToFiles(db);
        db.Database.Migrate();
        if (photosMoved)
        {
            // SQLite keeps the space of the dropped photos until the file is rebuilt.
            db.Database.ExecuteSqlRaw("VACUUM");
        }

        return NormalizeDates(db);
    }

    /// <summary>
    /// Up to 0.0.84 the photos were blobs in the table Photos. Before the migration MovePhotosToFiles drops that column,
    /// each photo is written to its file in the folder next to the database (see <see cref="PhotoFiles"/>).
    /// Returns whether the database had them.
    /// </summary>
    private static bool WritePhotosToFiles(FamilyTreeDbContext db)
    {
        if (!db.Database.GetPendingMigrations().Any(m => m.EndsWith("_MovePhotosToFiles", StringComparison.Ordinal))
            || PhotoFiles.FolderOf(db) is not { } folder)
        {
            return false;
        }

        var connection = db.Database.GetDbConnection();
        connection.Open();
        try
        {
            using (var check = connection.CreateCommand())
            {
                check.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Photos') WHERE name = 'Data'";
                if (check.ExecuteScalar() is not (long and > 0))
                {
                    return false;
                }
            }

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT PersonId, UpdatedAt, Data FROM Photos";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                PhotoFiles.Write(folder, reader.GetInt32(0), reader.GetDateTime(1), (byte[])reader.GetValue(2));
            }

            return true;
        }
        finally
        {
            connection.Close();
        }
    }

    /// <summary>
    /// Converts dates typed before the format was enforced to the stored form, e.g. "about 1850" to "ABT 1850".
    /// Unclear dates are left as they are; the start page lists them. Runs at every start, but only changes
    /// something (after a backup, e.g. "ahnenbaum.before-NormalizeDates-2026-12-21-153000.abdb") when there are dates to convert.
    /// </summary>
    private static int NormalizeDates(FamilyTreeDbContext db)
    {
        var changes = 0;
        var people = db.People.ToList();
        var marriages = db.Marriages.ToList();
        foreach (var p in people)
        {
            p.BirthDate = Normalized(p.BirthDate);
            p.DeathDate = Normalized(p.DeathDate);
        }
        foreach (var m in marriages)
        {
            m.Date = Normalized(m.Date);
            m.DivorceDate = Normalized(m.DivorceDate);
        }

        if (changes > 0)
        {
            // With the time, as this can happen again: an older copy would not have the dates of now.
            BackUp(db, $"NormalizeDates-{DateTime.Now:yyyy-MM-dd-HHmmss}");
            db.SaveChanges();
        }
        db.ChangeTracker.Clear();
        return changes;

        string? Normalized(string? text)
        {
            if (!GenealogyDate.TryNormalize(text, out var value) || value == text)
            {
                return text;
            }

            changes++;
            return value;
        }
    }

    /// <summary>
    /// Copies an existing database file before new migrations change it, e.g. "ahnenbaum.before-AddLastNames.abdb".
    /// Migrations that rebuild tables in SQLite cannot run in a single transaction, so this is the way back.
    /// </summary>
    private static void BackUpBeforeMigrating(FamilyTreeDbContext db)
    {
        var pending = db.Database.GetPendingMigrations().ToList();
        if (pending.Count == 0 || db.Database.GetAppliedMigrations().FirstOrDefault() is null)
        {
            return;
        }

        // Named after the first migration to come: the copy is the database as it was before it.
        BackUp(db, pending[0][(pending[0].IndexOf('_') + 1)..]);
    }

    /// <summary>
    /// Copies the database file to e.g. "ahnenbaum.before-AddLastNames.abdb". An older copy of that name is kept,
    /// as it may be the only good one, and the new one is called "ahnenbaum.before-AddLastNames-2.abdb".
    /// Returns the path of the copy, or null for a database without a file.
    /// </summary>
    public static string? BackUp(FamilyTreeDbContext db, string name)
    {
        if (FileOf(db) is not { } path)
        {
            return null;
        }

        var start = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $"{Path.GetFileNameWithoutExtension(path)}.before-{name}");
        var backup = start + Path.GetExtension(path);
        for (var number = 2; File.Exists(backup); number++)
        {
            backup = $"{start}-{number}{Path.GetExtension(path)}";
        }

        try
        {
            CopyTo(db, backup);
        }
        catch
        {
            // Half a copy, e.g. on a full disk, must not look like a good one.
            File.Delete(backup);
            throw;
        }

        return backup;
    }

    /// <summary>Copies the database, including changes not yet in its main file, to a new file. Returns false for a database without a file.</summary>
    public static bool CopyTo(FamilyTreeDbContext db, string targetPath)
    {
        if (FileOf(db) is not { } path)
        {
            return false;
        }

        using var source = new SqliteConnection(DatabaseFile.ConnectionString(path, SqliteOpenMode.ReadOnly));
        using var target = new SqliteConnection(DatabaseFile.ConnectionString(targetPath));
        source.Open();
        source.BackupDatabase(target);
        return true;
    }

    /// <summary>Replaces everything in the target database with the source, in one step. Both need the same schema.</summary>
    public static void CopyInto(FamilyTreeDbContext from, FamilyTreeDbContext to)
    {
        var (sourcePath, targetPath) = (FileOf(from), FileOf(to));
        if (sourcePath is null || targetPath is null)
        {
            throw new InvalidOperationException("Only databases stored in files can be copied.");
        }

        using var source = new SqliteConnection(DatabaseFile.ConnectionString(sourcePath, SqliteOpenMode.ReadOnly));
        using var target = new SqliteConnection(DatabaseFile.ConnectionString(targetPath));
        source.Open();
        target.Open();
        source.BackupDatabase(target);

        // The copy resets the journal mode; WAL is what EF Core creates databases with. The data is complete without it.
        try
        {
            using var command = target.CreateCommand();
            command.CommandText = "PRAGMA journal_mode = 'wal'";
            command.CommandTimeout = 2;
            command.ExecuteNonQuery();
        }
        catch (SqliteException)
        {
            // Another connection is busy right now.
        }
    }

    private static string? FileOf(FamilyTreeDbContext db)
    {
        var path = new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
        return string.IsNullOrEmpty(path) || path == ":memory:" || !File.Exists(path) ? null : path;
    }

    /// <summary>
    /// Early versions created the database with EnsureCreated, which records no migrations.
    /// Such a database is marked as having the migrations its tables already match,
    /// so that Migrate only adds what is missing instead of failing on existing tables.
    /// </summary>
    private static void AdoptDatabaseWithoutHistory(FamilyTreeDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var wasClosed = connection.State != System.Data.ConnectionState.Open;
        if (wasClosed)
        {
            connection.Open();
        }

        try
        {
            var history = db.GetService<IHistoryRepository>();
            if (history.Exists() || !TableExists("People"))
            {
                return;
            }

            var migrations = db.Database.GetMigrations().ToList();
            var applied = new List<string> { migrations.Single(m => m.EndsWith("_InitialCreate", StringComparison.Ordinal)) };
            if (TableExists("Marriages"))
            {
                applied.Add(migrations.Single(m => m.EndsWith("_AddMarriages", StringComparison.Ordinal)));
            }

            var version = ProductInfo.GetVersion();
            using var transaction = connection.BeginTransaction();
            Execute(history.GetCreateScript());
            foreach (var id in applied)
            {
                Execute(history.GetInsertScript(new HistoryRow(id, version)));
            }

            transaction.Commit();

            void Execute(string sql)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
#pragma warning disable CA2100 // The SQL comes from EF Core, not from user input.
                command.CommandText = sql;
#pragma warning restore CA2100
                command.ExecuteNonQuery();
            }
        }
        finally
        {
            if (wasClosed)
            {
                connection.Close();
            }
        }

        bool TableExists(string name)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "$name";
            parameter.Value = name;
            command.Parameters.Add(parameter);
            return command.ExecuteScalar() is long and > 0;
        }
    }
}
