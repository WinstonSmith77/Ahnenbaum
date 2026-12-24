using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Data;

/// <summary>
/// The photos are JPEG files in the folder "images" next to the database, named after the person and when the photo was set,
/// e.g. "17-639012345678901234.jpg". A file never changes once written: a new photo gets a new file, so that undo
/// and the safety copies of the database (e.g. "ahnenbaum.before-Import-….abdb") still find the picture they point to.
/// Files that no database in the folder uses any more are deleted at startup (<see cref="DeleteUnused"/>).
/// </summary>
public static class PhotoFiles
{
    public const string FolderName = "images";

    /// <summary>The folder of the photos of this database, or null for a database without a file.</summary>
    public static string? FolderOf(DbContext db) => FolderNextTo(new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource);

    /// <summary>The folder of the photos for the database file at <paramref name="databasePath"/>.</summary>
    public static string? FolderNextTo(string? databasePath) =>
        string.IsNullOrEmpty(databasePath) || databasePath == ":memory:"
            ? null
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databasePath))!, FolderName);

    public static string FileName(int personId, DateTime updatedAt) =>
        $"{personId}-{updatedAt.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)}.jpg";

    public static string PathOf(string folder, int personId, DateTime updatedAt) => Path.Combine(folder, FileName(personId, updatedAt));

    /// <summary>Whether <paramref name="name"/> looks like a photo file of this app (and nothing else, e.g. a path).</summary>
    public static bool IsPhotoFileName(string name) =>
        name.EndsWith(".jpg", StringComparison.Ordinal) && name[..^4].Split('-') is [var id, var ticks]
        && id.Length > 0 && ticks.Length > 0 && id.All(char.IsAsciiDigit) && ticks.All(char.IsAsciiDigit);

    /// <summary>Writes a photo, first to a temporary file, so that a failure never leaves half a picture.</summary>
    public static async Task WriteAsync(string folder, int personId, DateTime updatedAt, byte[] jpeg)
    {
        Directory.CreateDirectory(folder);
        var path = PathOf(folder, personId, updatedAt);
        var temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, jpeg);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Like <see cref="WriteAsync"/>, for the migration at startup.</summary>
    public static void Write(string folder, int personId, DateTime updatedAt, byte[] jpeg)
    {
        Directory.CreateDirectory(folder);
        var path = PathOf(folder, personId, updatedAt);
        var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, jpeg);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The photo, or null if its file is missing.</summary>
    public static async Task<byte[]?> ReadAsync(string folder, int personId, DateTime updatedAt)
    {
        var path = PathOf(folder, personId, updatedAt);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path) : null;
    }

    /// <summary>The first <paramref name="count"/> bytes of the photo, or null if its file is missing.</summary>
    public static async Task<byte[]?> ReadHeadAsync(string folder, int personId, DateTime updatedAt, int count)
    {
        var path = PathOf(folder, personId, updatedAt);
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = File.OpenRead(path);
        var buffer = new byte[Math.Min(count, stream.Length)];
        await stream.ReadExactlyAsync(buffer);
        return buffer;
    }

    /// <summary>
    /// Deletes the photo files that no database next to <paramref name="databasePath"/> points to: neither the database itself
    /// nor its safety copies. Run at startup, when undo has forgotten everything. Returns how many files were deleted.
    /// </summary>
    public static int DeleteUnused(string databasePath)
    {
        var folder = FolderNextTo(databasePath);
        if (folder is null || !Directory.Exists(folder))
        {
            return 0;
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        var databases = Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(databasePath))!)
            .Where(f => f.EndsWith(".abdb", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".db", StringComparison.OrdinalIgnoreCase));
        foreach (var database in databases)
        {
            if (!TryAddUsed(database, used))
            {
                // A database that cannot be read might still need its photos: then nothing is deleted.
                return 0;
            }
        }

        var deleted = 0;
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(file);
            if (name.EndsWith(".jpg.tmp", StringComparison.Ordinal) || IsPhotoFileName(name) && !used.Contains(name))
            {
                File.Delete(file);
                deleted++;
            }
        }

        return deleted;
    }

    private static bool TryAddUsed(string database, HashSet<string> used)
    {
        try
        {
            using var connection = new SqliteConnection($"Data Source={database};Mode=ReadOnly;Pooling=False");
            connection.Open();
            using var check = connection.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Photos'";
            if (check.ExecuteScalar() is not (long and > 0))
            {
                return true;
            }

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT PersonId, UpdatedAt FROM Photos";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                used.Add(FileName(reader.GetInt32(0), reader.GetDateTime(1)));
            }

            return true;
        }
        catch (SqliteException)
        {
            return false;
        }
    }
}
