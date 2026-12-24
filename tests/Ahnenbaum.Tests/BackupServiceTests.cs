using System.IO.Compression;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ahnenbaum.Tests;

public sealed class BackupServiceTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-backup-").FullName;
    private readonly string oneDrive;
    private readonly Factory factory;

    public BackupServiceTests()
    {
        oneDrive = Path.Combine(directory, "OneDrive");
        factory = Open(Path.Combine(directory, "source.abdb"));
        using var db = factory.CreateDbContext();
        DatabaseMigrator.Migrate(db);
        Add("Max");
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static Factory Open(string path) => new(new DbContextOptionsBuilder<FamilyTreeDbContext>()
        .UseSqlite($"Data Source={path};Pooling=False").Options);

    private void Add(string firstName)
    {
        using var db = factory.CreateDbContext();
        db.People.Add(new Person { FirstName = firstName });
        db.SaveChanges();
    }

    private BackupService Service() => new(factory, new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Backup:OneDrivePath"] = oneDrive }).Build(),
        NullLogger<BackupService>.Instance);

    private List<string> NamesIn(Stream zip)
    {
        using var archive = new ZipArchive(zip);
        var entry = Assert.Single(archive.Entries);
        Assert.Equal("ahnenbaum.abdb", entry.Name);
        var path = Path.Combine(directory, $"{Guid.NewGuid()}.abdb");
        entry.ExtractToFile(path);
        using var db = Open(path).CreateDbContext();
        return db.People.OrderBy(p => p.Id).Select(p => p.FirstName).ToList();
    }

    [Fact]
    public async Task The_zip_holds_a_working_copy_of_the_database() =>
        Assert.Equal(["Max"], NamesIn(new MemoryStream(await Service().CreateZipAsync())));

    [Fact]
    public async Task Replaces_the_last_copy_in_OneDrive()
    {
        Directory.CreateDirectory(oneDrive);
        var path = await Service().CopyToOneDriveAsync();
        Assert.Equal(Path.Combine(oneDrive, "ahnenbaum.zip"), path);

        Add("Ann");
        await Service().CopyToOneDriveAsync();

        Assert.Equal([path!], Directory.GetFiles(oneDrive));
        using var file = File.OpenRead(path!);
        Assert.Equal(["Max", "Ann"], NamesIn(file));
    }

    [Fact]
    public async Task Without_a_OneDrive_folder_nothing_is_copied()
    {
        Assert.Null(await Service().CopyToOneDriveAsync());
        Assert.False(Directory.Exists(oneDrive));
    }

    private List<string> Names(string? file = null)
    {
        using var db = (file is null ? factory : Open(Path.Combine(directory, file))).CreateDbContext();
        return db.People.OrderBy(p => p.Id).Select(p => p.FirstName).ToList();
    }

    [Fact]
    public async Task Restores_the_copy_and_keeps_the_database_of_now_under_a_new_name()
    {
        Directory.CreateDirectory(oneDrive);
        await Service().CopyToOneDriveAsync();
        Add("Ann");

        var (found, inspectError) = await Service().InspectOneDriveAsync();
        Assert.Null(inspectError);
        Assert.Equal(1, found!.People);
        Assert.Equal(["Max", "Ann"], Names());

        // A connection that stays open, as in the running app, sees the restored data.
        using var open = factory.CreateDbContext();
        await open.Database.OpenConnectionAsync();
        Assert.Equal(2, open.People.Count());

        var (restored, previous, error) = await Service().RestoreFromOneDriveAsync();

        Assert.Null(error);
        Assert.Equal(1, restored!.People);
        Assert.Equal(["Max"], Names());
        Assert.Equal(1, open.People.Count());
        Assert.Equal("wal", open.Database.SqlQueryRaw<string>("SELECT journal_mode AS Value FROM pragma_journal_mode").Single());
        Assert.StartsWith("source.before-Restore-", previous);
        Assert.Equal(["Max", "Ann"], Names(previous));

        Add("Eve");
        Assert.Equal(["Max", "Eve"], Names());
    }

    [Fact]
    public async Task Restores_backups_made_before_the_file_extension_changed()
    {
        Directory.CreateDirectory(oneDrive);
        var copy = Path.Combine(directory, "copy.abdb");
        using (var db = factory.CreateDbContext())
        {
            DatabaseMigrator.CopyTo(db, copy);
        }

        WriteZip("ahnenbaum.db", await File.ReadAllBytesAsync(copy));
        Add("Ann");

        var (_, _, error) = await Service().RestoreFromOneDriveAsync();

        Assert.Null(error);
        Assert.Equal(["Max"], Names());
    }

    [Fact]
    public async Task Refuses_missing_damaged_and_newer_backups_without_changing_anything()
    {
        await Refused("No OneDrive folder was found on this computer.");
        Directory.CreateDirectory(oneDrive);
        await Refused("There is no backup in the OneDrive folder yet.");

        var zip = Path.Combine(oneDrive, BackupService.OneDriveFileName);
        await File.WriteAllTextAsync(zip, "not a zip file");
        await Refused("The backup is damaged or not from Ahnenbaum.");

        WriteZip("other.txt", "hello"u8.ToArray());
        await Refused("The backup is damaged or not from Ahnenbaum.");
        WriteZip("ahnenbaum.abdb", new byte[5000].Select(_ => (byte)'x').ToArray());
        await Refused("The backup is damaged or not from Ahnenbaum.");
        WriteZip("ahnenbaum.abdb", []);
        await Refused("The backup is damaged or not from Ahnenbaum.");

        var newer = Path.Combine(directory, "newer.abdb");
        using (var db = Open(newer).CreateDbContext())
        {
            DatabaseMigrator.Migrate(db);
            await db.Database.ExecuteSqlRawAsync("INSERT INTO __EFMigrationsHistory VALUES ('29990101000000_Future', '99.0.0')");
        }
        WriteZip("ahnenbaum.abdb", await File.ReadAllBytesAsync(newer));
        await Refused("The backup was made by a newer version of Ahnenbaum. Please update the app first.");

        async Task Refused(string expected)
        {
            Assert.Equal((null, expected), await Service().InspectOneDriveAsync());
            Assert.Equal((null, null, expected), await Service().RestoreFromOneDriveAsync());
            Assert.Equal(["Max"], Names());
            Assert.Empty(Directory.GetFiles(directory, "*.before-*"));
        }
    }

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    [Fact]
    public async Task The_zip_holds_the_photos_and_restoring_brings_them_back()
    {
        Directory.CreateDirectory(oneDrive);
        var people = new PersonService(factory);
        Assert.Null(await people.SetPhotoAsync(1, Jpeg));
        await Service().CopyToOneDriveAsync();

        using (var archive = await ZipFile.OpenReadAsync(Path.Combine(oneDrive, BackupService.OneDriveFileName)))
        {
            var photo = Assert.Single(archive.Entries, e => e.FullName.StartsWith("images/", StringComparison.Ordinal));
            Assert.True(PhotoFiles.IsPhotoFileName(photo.Name));
        }

        Assert.Null(await people.SetPhotoAsync(1, [.. Jpeg, 9]));
        var (restored, _, error) = await Service().RestoreFromOneDriveAsync();

        Assert.Null(error);
        Assert.Equal(1, restored!.Photos);
        Assert.Equal(Jpeg, (await people.GetMainPhotoAsync(1))?.Data);
        // The photo of before the restore stays for the copy kept of that database.
        Assert.Equal(2, Directory.GetFiles(Path.Combine(directory, PhotoFiles.FolderName), "*.jpg").Length);
    }

    [Fact]
    public async Task Restores_backups_with_the_photos_inside_the_database()
    {
        Directory.CreateDirectory(oneDrive);
        var old = Path.Combine(Directory.CreateTempSubdirectory("ahnenbaum-old-").FullName, "ahnenbaum.abdb");
        try
        {
            using (var db = Open(old).CreateDbContext())
            {
                await db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().Single(m => m.EndsWith("_AddGroups", StringComparison.Ordinal)));
                await db.Database.ExecuteSqlRawAsync("""
                    INSERT INTO People (Id, FirstNames, Sex) VALUES (1, '["Old"]', 1);
                    INSERT INTO Photos (PersonId, Data, UpdatedAt) VALUES (1, X'FFD8FFE0010203', '2026-12-20 10:30:00');
                    """);
            }

            WriteZip("ahnenbaum.abdb", await File.ReadAllBytesAsync(old));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(old)!, recursive: true);
        }

        var (restored, _, error) = await Service().RestoreFromOneDriveAsync();

        Assert.Null(error);
        Assert.Equal(1, restored!.Photos);
        Assert.Equal(["Old"], Names());
        Assert.Equal(Jpeg, (await new PersonService(factory).GetMainPhotoAsync(1))?.Data);
    }

    [Fact]
    public async Task Refuses_a_backup_whose_photo_is_missing()
    {
        Directory.CreateDirectory(oneDrive);
        Assert.Null(await new PersonService(factory).SetPhotoAsync(1, Jpeg));
        var copy = Path.Combine(directory, "copy.abdb");
        using (var db = factory.CreateDbContext())
        {
            DatabaseMigrator.CopyTo(db, copy);
        }

        WriteZip("ahnenbaum.abdb", await File.ReadAllBytesAsync(copy));

        Assert.Equal((null, "The backup is damaged or not from Ahnenbaum."), await Service().InspectOneDriveAsync());
    }

    private void WriteZip(string name, byte[] data)
    {
        var zip = Path.Combine(oneDrive, BackupService.OneDriveFileName);
        File.Delete(zip);
        using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        using var stream = archive.CreateEntry(name).Open();
        stream.Write(data);
    }

    private sealed class Factory(DbContextOptions<FamilyTreeDbContext> options) : IDbContextFactory<FamilyTreeDbContext>
    {
        public FamilyTreeDbContext CreateDbContext() => new(options);
    }
}
