using System.IO.Compression;
using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>Backs up the database as a zip file, for the download and for the OneDrive folder of this computer.</summary>
public class BackupService(IDbContextFactory<FamilyTreeDbContext> factory, IConfiguration configuration)
{
    /// <summary>Always the same name in OneDrive, so that a new backup replaces the last one (OneDrive keeps older versions itself).</summary>
    public const string OneDriveFileName = "ahnenbaum.zip";

    /// <summary>A zip file with a complete copy of the database, made safely while the app is running.</summary>
    public async Task<byte[]> CreateZipAsync()
    {
        var folder = Directory.CreateTempSubdirectory("ahnenbaum-");
        try
        {
            var copy = Path.Combine(folder.FullName, "ahnenbaum.db");
            await using (var db = await factory.CreateDbContextAsync())
            {
                if (!DatabaseMigrator.CopyTo(db, copy))
                    throw new InvalidOperationException("The database is not stored in a file.");
            }

            using var zip = new MemoryStream();
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
                archive.CreateEntryFromFile(copy, "ahnenbaum.db", CompressionLevel.Optimal);
            return zip.ToArray();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Writes the zip file to the OneDrive folder, replacing an existing one.
    /// Returns its path, or null when this computer has no OneDrive folder.
    /// </summary>
    public async Task<string?> CopyToOneDriveAsync()
    {
        if (FindOneDrive() is not { } folder)
            return null;

        var path = Path.Combine(folder, OneDriveFileName);
        // Written next to it first, so that a failure never destroys the last backup. OneDrive does not sync .tmp files.
        var temporary = path + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, await CreateZipAsync());
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        return path;
    }

    /// <summary>The OneDrive folder: the setting "Backup:OneDrivePath", else where Windows or macOS keep it.</summary>
    public string? FindOneDrive()
    {
        if (configuration["Backup:OneDrivePath"] is { } configured)
            return Directory.Exists(configured) ? configured : null;

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var cloudStorage = Path.Combine(home, "Library", "CloudStorage");
        return new[] { "OneDriveConsumer", "OneDrive", "OneDriveCommercial" }
            .Select(Environment.GetEnvironmentVariable)
            .Append(Path.Combine(home, "OneDrive"))
            .Append(Path.Combine(cloudStorage, "OneDrive-Personal"))
            .Concat(Directory.Exists(cloudStorage) ? Directory.GetDirectories(cloudStorage, "OneDrive-*").Order() : [])
            .FirstOrDefault(Directory.Exists);
    }
}
