using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Data;

/// <summary>A person or couple with a photo whose file is missing, and the form to correct that.</summary>
public record MissingPhoto(string Who, string EditUrl);

/// <summary>
/// The photos are JPEG files in the folder "images" next to the database, named after the person or couple (see <see cref="PhotoNames"/>);
/// one without a stored name is named after the id and when it was set, e.g. "17-639012345678901234.jpg" or "m5-639012345678901234.jpg". A file never changes once written: a new photo gets a new file, so that undo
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

    public static string MarriageFileName(int marriageId, DateTime updatedAt) => $"m{FileName(marriageId, updatedAt)}";

    public static string PathOf(string folder, int personId, DateTime updatedAt) => Path.Combine(folder, FileName(personId, updatedAt));

    /// <summary>Whether <paramref name="name"/> looks like a photo file of this app (and nothing else, e.g. a path).</summary>
    public static bool IsPhotoFileName(string name) =>
        name.EndsWith(".jpg", StringComparison.Ordinal) && name.AsSpan().IndexOfAny('/', '\\', ':') < 0
        && (name[..^4].Contains('_', StringComparison.Ordinal)
            || name[(name[0] == 'm' ? 1 : 0)..^4].Split('-') is [var id, var ticks]
            && id.Length > 0 && ticks.Length > 0 && id.All(char.IsAsciiDigit) && ticks.All(char.IsAsciiDigit));

    /// <summary>Writes a photo, first to a temporary file, so that a failure never leaves half a picture.</summary>
    public static async Task WriteAsync(string folder, string name, byte[] jpeg)
    {
        var (path, temporary) = Prepare(folder, name);
        await File.WriteAllBytesAsync(temporary, jpeg);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Like <see cref="WriteAsync"/>, for the migration at startup.</summary>
    public static void Write(string folder, int personId, DateTime updatedAt, byte[] jpeg)
    {
        var (path, temporary) = Prepare(folder, FileName(personId, updatedAt));
        File.WriteAllBytes(temporary, jpeg);
        File.Move(temporary, path, overwrite: true);
    }

    private static (string Path, string Temporary) Prepare(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        return (path, path + ".tmp");
    }

    /// <summary>The photo, or null if its file is missing.</summary>
    public static async Task<byte[]?> ReadAsync(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path) : null;
    }

    /// <summary>The first <paramref name="count"/> bytes of the photo, or null if its file is missing.</summary>
    public static async Task<byte[]?> ReadHeadAsync(string folder, string name, int count)
    {
        var path = Path.Combine(folder, name);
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
    /// A file with a name like "Anna_Doe_2.jpg" is only deleted if it is named like one of <paramref name="ownNames"/> or like a used one,
    /// as it could else be a file of the user, such as "IMG_2296.jpg".
    /// </summary>
    public static int DeleteUnused(string databasePath, IEnumerable<string>? ownNames = null)
    {
        var folder = FolderNextTo(databasePath);
        if (folder is null || !Directory.Exists(folder))
        {
            return 0;
        }

        // Windows and macOS ignore the case of file names, so a used file may be written differently.
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var database in DatabasesNextTo(Path.GetFullPath(databasePath)))
        {
            if (!TryAddUsed(database, used))
            {
                // A database that cannot be read might still need its photos: then nothing is deleted.
                return 0;
            }
        }

        var own = used.Concat(ownNames ?? []).Select(WithoutIndex).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var deleted = 0;
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(file);
            if (!name.EndsWith(".jpg.tmp", StringComparison.Ordinal) && (!IsPhotoFileName(name) || used.Contains(name) || name.Contains('_', StringComparison.Ordinal) && !own.Contains(WithoutIndex(name))))
            {
                continue;
            }

            try
            {
                File.Delete(file);
                deleted++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // In use by another program: it only takes space, and the next start tries again.
            }
        }

        return deleted;
    }

    /// <summary>"Anna_Doe_2.jpg" and "Anna_Doe.jpg" as "Anna_Doe".</summary>
    private static string WithoutIndex(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var index = name.LastIndexOf('_');
        return index > 0 && index < name.Length - 1 && name.AsSpan(index + 1).IndexOfAnyExceptInRange('0', '9') < 0 ? name[..index] : name;
    }

    /// <summary>The database itself, whatever its extension, its safety copies, and all others that look like one.</summary>
    private static IEnumerable<string> DatabasesNextTo(string databasePath)
    {
        string[] extensions = [Path.GetExtension(DatabaseFile.Name), Path.GetExtension(DatabaseFile.OldName), Path.GetExtension(databasePath)];
        var copies = Path.GetFileNameWithoutExtension(databasePath) + ".before-";
        return Directory.EnumerateFiles(Path.GetDirectoryName(databasePath)!)
            .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)
                || Path.GetFileName(f).StartsWith(copies, StringComparison.OrdinalIgnoreCase)
                    && !f.EndsWith("-wal", StringComparison.Ordinal) && !f.EndsWith("-shm", StringComparison.Ordinal) && !f.EndsWith("-journal", StringComparison.Ordinal))
            .Append(databasePath)
            .Distinct();
    }

    /// <summary>The people and couples who have a photo whose file is in none of the <paramref name="folders"/>.</summary>
    public static async Task<List<MissingPhoto>> FindMissingAsync(FamilyTreeDbContext db, params string[] folders)
    {
        bool IsMissing(IPhoto photo) => !folders.Any(folder => File.Exists(Path.Combine(folder, photo.FileName)));

        var ofPeople = await db.Photos.AsNoTracking().Include(p => p.Person).ThenInclude(p => p!.LastName).OrderBy(p => p.PersonId).ToListAsync();
        var ofCouples = await db.MarriagePhotos.AsNoTracking()
            .Include(p => p.Marriage).ThenInclude(m => m!.Person1).ThenInclude(p => p!.LastName)
            .Include(p => p.Marriage).ThenInclude(m => m!.Person2).ThenInclude(p => p!.LastName)
            .OrderBy(p => p.MarriageId).ToListAsync();
        return
        [
            .. ofPeople.Where(IsMissing).DistinctBy(p => p.PersonId)
                .Select(p => new MissingPhoto(p.Person!.FullName, $"person/{p.PersonId}/edit")),
            .. ofCouples.Where(IsMissing).DistinctBy(p => p.MarriageId)
                .Select(p => new MissingPhoto($"{p.Marriage!.Person1!.FullName} & {p.Marriage.Person2!.FullName}", $"marriage/{p.MarriageId}/edit")),
        ];
    }

    /// <summary>
    /// The names of the photo files the database file at <paramref name="databasePath"/> points to.
    /// Safety copies can have an older format, without one or both of the tables.
    /// </summary>
    public static List<string> NamesUsedBy(string databasePath)
    {
        using var connection = new SqliteConnection(ReadOnly(databasePath));
        connection.Open();
        return
        [
            .. Read("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Photos'", "Photos", "PersonId", FileName),
            .. Read("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'MarriagePhotos'", "MarriagePhotos", "MarriageId", MarriageFileName),
        ];

        List<string> Read(string exists, string table, string owner, Func<int, DateTime, string> nameOf)
        {
            var names = new List<string>();
            using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Only the fixed texts above.
            command.CommandText = exists;
            if (command.ExecuteScalar() is not (long and > 0))
            {
                return names;
            }

            command.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = 'FileName'";
            var stored = command.ExecuteScalar() is long and > 0 ? "FileName" : "NULL";
            command.CommandText = $"SELECT {owner}, UpdatedAt, {stored} FROM {table}";
#pragma warning restore CA2100
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                names.Add(reader.IsDBNull(2) ? nameOf(reader.GetInt32(0), reader.GetDateTime(1)) : reader.GetString(2));
            }

            return names;
        }
    }

    /// <summary>
    /// How to open a database only to read it. SQLite would leave two files next to it ("-shm" and "-wal"), which a connection that only reads cannot delete again.
    /// "immutable" prevents that, but ignores changes that a crash left in a file ending in "-wal" or "-journal", so it is only for databases without any.
    /// </summary>
    private static string ReadOnly(string databasePath)
    {
        var path = Path.GetFullPath(databasePath);
        var source = path;
        if (new FileInfo(path + "-wal") is not { Exists: true, Length: > 0 } && !File.Exists(path + "-journal"))
        {
            // As an address: with slashes only, and without the signs that have a meaning there.
            var address = path.Replace("%", "%25", StringComparison.Ordinal).Replace("#", "%23", StringComparison.Ordinal).Replace("?", "%3F", StringComparison.Ordinal);
            address = OperatingSystem.IsWindows() ? address.Replace('\\', '/') : address;
            source = $"file://{(address.StartsWith('/') ? "" : "/")}{address}?immutable=1";
        }

        return DatabaseFile.ConnectionString(source, SqliteOpenMode.ReadOnly);
    }

    private static bool TryAddUsed(string database, HashSet<string> used)
    {
        try
        {
            used.UnionWith(NamesUsedBy(database));
            return true;
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException or InvalidCastException or FormatException or OverflowException)
        {
            // Damaged, or the database of another program with other values in a table of the same name.
            return false;
        }
    }
}
