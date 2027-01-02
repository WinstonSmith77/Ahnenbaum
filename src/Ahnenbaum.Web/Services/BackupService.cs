using System.IO.Compression;
using System.Text.Json;
using Ahnenbaum.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>What a backup contains, and the names of the people of whom a photo is missing in it (and next to the database of now).</summary>
public record BackupInfo(string Path, DateTime SavedAt, int People, int Marriages, int Photos, IReadOnlyList<string> WithMissingPhotos);

/// <summary>
/// Backs up the database as a zip file, for a folder picked in the browser and for the OneDrive folder of this computer,
/// and restores it from such a file. The other exports are written to and found in OneDrive here too.
/// </summary>
public class BackupService(IDbContextFactory<FamilyTreeDbContext> factory, IConfiguration configuration, ILogger<BackupService> logger)
{
    /// <summary>Always the same name in OneDrive, so that a new backup replaces the last one (OneDrive keeps older versions itself).</summary>
    public const string OneDriveFileName = "ahnenbaum.zip";
    public const string OneDriveJsonName = "ahnenbaum.json";
    public const string OneDriveGedcomName = "ahnenbaum.ged";

    /// <summary>The largest backup accepted from the browser, which is also about the largest that <see cref="CreateZipAsync"/> can make.</summary>
    public const long MaxFileBytes = int.MaxValue;

    /// <summary>The environment variables in which OneDrive on Windows keeps its folder.</summary>
    private static readonly string[] OneDriveVariables = ["OneDriveConsumer", "OneDrive", "OneDriveCommercial"];

    /// <summary>
    /// A zip file with a complete copy of the database, made safely while the app is running,
    /// the description of its format (see <see cref="DatabaseDescription"/>) and the photos it uses in the folder "images" (see <see cref="PhotoFiles"/>).
    /// </summary>
    public async Task<byte[]> CreateZipAsync()
    {
        var folder = Directory.CreateTempSubdirectory("ahnenbaum-");
        try
        {
            var copy = Path.Combine(folder.FullName, DatabaseFile.Name);
            string? photos;
            await using (var db = await factory.CreateDbContextAsync())
            {
                if (!DatabaseMigrator.CopyTo(db, copy))
                {
                    throw new InvalidOperationException("The database is not stored in a file.");
                }

                photos = PhotoFiles.FolderOf(db);
            }

            using var zip = new MemoryStream();
            await using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
            {
                await archive.CreateEntryFromFileAsync(copy, DatabaseFile.Name, CompressionLevel.Optimal);
                await using (var description = new StreamWriter(await archive.CreateEntry(DatabaseDescription.FileNameFor(DatabaseFile.Name)).OpenAsync()))
                {
                    await description.WriteAsync(DatabaseDescription.Text);
                }

                foreach (var name in PhotoFiles.NamesUsedBy(copy))
                {
                    var file = Path.Combine(photos!, name);
                    if (File.Exists(file))
                    {
                        // JPEGs are compressed already.
                        await archive.CreateEntryFromFileAsync(file, $"{PhotoFiles.FolderName}/{name}", CompressionLevel.NoCompression);
                    }
                    else
                    {
                        // The start page and a restore say so too.
                        logger.LogWarning("The photo file {Name} is missing and is not in the backup.", name);
                    }
                }
            }

            return zip.ToArray();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Writes a file to the OneDrive folder, replacing an existing one of that name.
    /// Returns its path, or null (without creating the contents) when this computer has no OneDrive folder.
    /// </summary>
    public async Task<string?> WriteToOneDriveAsync(string name, Func<Task<byte[]>> create)
    {
        if (FindOneDrive() is not { } folder)
        {
            return null;
        }

        var path = Path.Combine(folder, name);
        // Written next to it first, so that a failure never destroys the last file. OneDrive does not sync .tmp files.
        var temporary = path + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, await create());
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        return path;
    }

    /// <summary>The path of the JSON export in OneDrive, or an error message (a UI text key).</summary>
    public (string? Path, string? Error) FindOneDriveJson()
    {
        var (path, error) = FindInOneDrive(OneDriveJsonName);
        return path is null && error is null ? (null, "There is no JSON export in the OneDrive folder yet.") : (path, error);
    }

    /// <summary>The path of the backup in OneDrive, or an error message (a UI text key).</summary>
    public (string? Path, string? Error) FindOneDriveBackup()
    {
        var (path, error) = FindInOneDrive(OneDriveFileName);
        return path is null && error is null ? (null, "There is no backup in the OneDrive folder yet.") : (path, error);
    }

    /// <summary>The path of a file in OneDrive; neither path nor error if there is a folder, but no such file.</summary>
    private (string? Path, string? Error) FindInOneDrive(string name)
    {
        if (FindOneDrive() is not { } folder)
        {
            return (null, "No OneDrive folder was found on this computer.");
        }

        var path = Path.Combine(folder, name);
        return (File.Exists(path) ? path : null, null);
    }

    /// <summary>Checks the backup at <paramref name="path"/> without changing anything. Returns what it contains, or an error message (a UI text key).</summary>
    public Task<(BackupInfo? Backup, string? Error)> InspectAsync(string path) => OpenBackupAsync(path, (_, _) => { });

    /// <summary>
    /// Replaces the database with the backup at <paramref name="path"/>. The database of now is kept next to it under a new name,
    /// e.g. "ahnenbaum.before-Restore-2026-12-23-153000.abdb", whose name is returned too.
    /// Its contents are swapped rather than the file itself, because the running app has the file open.
    /// </summary>
    public async Task<(BackupInfo? Restored, string? Previous, string? Error)> RestoreAsync(string path)
    {
        string? previous = null;
        var (restored, error) = await OpenBackupAsync(path, (live, backup) =>
        {
            previous = DatabaseMigrator.BackUp(live, $"Restore-{DateTime.Now:yyyy-MM-dd-HHmmss}")
                ?? throw new InvalidOperationException("The database is not stored in a file.");
            // The photos first; the ones of now stay, as the copy just made still points to them.
            CopyPhotos(backup, PhotoFiles.FolderOf(live)!);
            DatabaseMigrator.CopyInto(backup, live);
        });
        return (restored, error is null ? Path.GetFileName(previous) : null, error);
    }

    /// <summary>Unpacks the backup to a temporary folder, checks it, brings it up to the current schema and hands it to <paramref name="use"/>.</summary>
    private async Task<(BackupInfo? Backup, string? Error)> OpenBackupAsync(string path, Action<FamilyTreeDbContext, FamilyTreeDbContext> use)
    {
        var folder = Directory.CreateTempSubdirectory("ahnenbaum-");
        try
        {
            var copy = Path.Combine(folder.FullName, DatabaseFile.Name);
            BackupInfo info;
            // Photos whose names this system takes for the same file, but the one of the backup did not.
            var renamed = new Dictionary<string, string>();
            await using var backup = new FamilyTreeDbContext(new DbContextOptionsBuilder<FamilyTreeDbContext>()
                .UseSqlite(DatabaseFile.ConnectionString(copy)).Options);
            try
            {
                await using (var archive = await ZipFile.OpenReadAsync(path))
                {
                    if ((archive.GetEntry(DatabaseFile.Name) ?? archive.GetEntry(DatabaseFile.OldName)) is not { } entry)
                    {
                        return (null, "The backup is damaged or not from Ahnenbaum.");
                    }

                    await entry.ExtractToFileAsync(copy);

                    // Only files named like photos, so that no entry can write outside the folder.
                    var photos = Path.Combine(folder.FullName, PhotoFiles.FolderName);
                    Directory.CreateDirectory(photos);
                    foreach (var photo in archive.Entries.Where(e =>
                        e.FullName.StartsWith(PhotoFiles.FolderName + "/", StringComparison.Ordinal) && PhotoFiles.IsPhotoFileName(e.Name)
                        && e.FullName.Length == PhotoFiles.FolderName.Length + 1 + e.Name.Length))
                    {
                        var name = photo.Name;
                        if (File.Exists(Path.Combine(photos, name)))
                        {
                            renamed[name] = name = PhotoNames.Free(photos, Path.GetFileNameWithoutExtension(name));
                        }

                        await photo.ExtractToFileAsync(Path.Combine(photos, name));
                    }
                }

                var check = await backup.Database.SqlQueryRaw<string>("SELECT integrity_check AS Value FROM pragma_integrity_check").ToListAsync();
                var applied = (await backup.Database.GetAppliedMigrationsAsync()).ToList();
                if (check is not ["ok"] || applied.Count == 0)
                {
                    return (null, "The backup is damaged or not from Ahnenbaum.");
                }

                if (applied.Except(backup.Database.GetMigrations()).Any())
                {
                    return (null, "The backup was made by a newer version of Ahnenbaum. Please update the app first.");
                }

                // Backups from before the photos became files have them in the database: the migration writes them out.
                DatabaseMigrator.Migrate(backup);
                List<IPhoto> saved = [.. await backup.Photos.ToListAsync(), .. await backup.MarriagePhotos.ToListAsync()];
                // Names lead to files that are read and copied: none may point outside the folder.
                if (saved.Exists(p => p.SavedName is { } name && !PhotoFiles.IsPhotoFileName(name)))
                {
                    return (null, "The backup is damaged or not from Ahnenbaum.");
                }

                foreach (var photo in saved.Where(p => p.SavedName is not null && renamed.ContainsKey(p.SavedName)))
                {
                    photo.SavedName = renamed[photo.SavedName!];
                }

                await backup.SaveChangesAsync();
                await using var current = await factory.CreateDbContextAsync();
                string[] folders = [PhotoFiles.FolderOf(backup)!, .. PhotoFiles.FolderOf(current) is { } own ? [own] : Array.Empty<string>()];
                // A missing photo is no reason to refuse everything else.
                var missing = await PhotoFiles.FindMissingAsync(backup, folders);
                info = new BackupInfo(path, File.GetLastWriteTime(path),
                    await backup.People.CountAsync(), await backup.Marriages.CountAsync(),
                    await backup.Photos.CountAsync() + await backup.MarriagePhotos.CountAsync(),
                    missing.ConvertAll(m => m.Who));
            }
            catch (Exception e) when (e is InvalidDataException or SqliteException or DbUpdateException or InvalidOperationException
                or InvalidCastException or FormatException or JsonException)
            {
                logger.LogError(e, "The backup cannot be used.");
                return (null, "The backup is damaged or not from Ahnenbaum.");
            }

            await using var live = await factory.CreateDbContextAsync();
            try
            {
                use(live, backup);
            }
            catch (Exception e) when (e is SqliteException or DbUpdateException or IOException or UnauthorizedAccessException)
            {
                // E.g. a full disk, or another program using the database. It is replaced in one step, so nothing of it changed.
                logger.LogError(e, "The backup could not be restored.");
                return (null, "The data could not be replaced, so nothing was changed. Maybe the disk is full or another program is using the database.");
            }

            return (info, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "The backup could not be read.");
            return (null, "The backup could not be read.");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Copies the photo files of <paramref name="backup"/> that are not in <paramref name="to"/> yet. A file there with the same name can be another picture,
    /// e.g. after an import without the times, or damaged: it is kept for the copies of the database, and the photo of the backup gets another name.
    /// </summary>
    private static void CopyPhotos(FamilyTreeDbContext backup, string to)
    {
        Directory.CreateDirectory(to);
        var from = PhotoFiles.FolderOf(backup)!;
        List<IPhoto> photos = [.. backup.Photos, .. backup.MarriagePhotos];
        var names = photos.Select(p => p.FileName).ToHashSet(PhotoNames.Comparer);
        foreach (var photo in photos)
        {
            var file = Path.Combine(from, photo.FileName);
            if (!File.Exists(file))
            {
                continue;
            }

            if (photo.SavedName is { } saved && IsAnotherPicture(saved))
            {
                // The same name with another index, or the one an earlier restore of this picture has given it.
                var stem = Path.GetFileNameWithoutExtension(saved);
                var index = stem.LastIndexOf('_');
                stem = index > 0 && stem[(index + 1)..].All(char.IsAsciiDigit) ? stem[..index] : stem;
                photo.SavedName = PhotoNames.Free(to, stem, other => PhotoNames.Same(other, file), names);
                names.Add(photo.FileName);
            }
            else if (IsAnotherPicture(photo.FileName))
            {
                do
                {
                    photo.UpdatedAt = photo.UpdatedAt.AddTicks(1);
                }
                while (names.Contains(photo.FileName) || IsAnotherPicture(photo.FileName));
                names.Add(photo.FileName);
            }

            var target = Path.Combine(to, photo.FileName);
            if (!File.Exists(target))
            {
                File.Copy(file, target + ".tmp", overwrite: true);
                File.Move(target + ".tmp", target);
            }

            bool IsAnotherPicture(string name)
            {
                var existing = new FileInfo(Path.Combine(to, name));
                return existing.Exists && (existing.Length != new FileInfo(file).Length || !File.ReadAllBytes(existing.FullName).AsSpan().SequenceEqual(File.ReadAllBytes(file)));
            }
        }

        backup.SaveChanges();
    }

    /// <summary>The OneDrive folder: the setting "Backup:OneDrivePath", else where Windows or macOS keep it.</summary>
    private string? FindOneDrive()
    {
        if (configuration["Backup:OneDrivePath"] is { } configured)
        {
            return Directory.Exists(configured) ? configured : null;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var cloudStorage = Path.Combine(home, "Library", "CloudStorage");
        return OneDriveVariables
            .Select(Environment.GetEnvironmentVariable)
            .Append(Path.Combine(home, "OneDrive"))
            .Append(Path.Combine(cloudStorage, "OneDrive-Personal"))
            .Concat(Directory.Exists(cloudStorage) ? Directory.GetDirectories(cloudStorage, "OneDrive-*").Order() : [])
            .FirstOrDefault(Directory.Exists);
    }
}
