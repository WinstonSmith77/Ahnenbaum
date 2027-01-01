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
    private readonly TestFactory factory;

    public BackupServiceTests()
    {
        oneDrive = Path.Combine(directory, "OneDrive");
        factory = TestFactory.Migrated(Path.Combine(directory, "source.abdb"));
        Add("Max");
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private void Add(string firstName)
    {
        using var db = factory.CreateDbContext();
        db.People.Add(new Person { FirstName = firstName });
        db.SaveChanges();
    }

    private BackupService Service() => new(factory, new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Backup:OneDrivePath"] = oneDrive }).Build(),
        NullLogger<BackupService>.Instance);

    /// <summary>What the menu does for "Database backup" with "OneDrive".</summary>
    private Task<string?> BackUpToOneDriveAsync() => Service().WriteToOneDriveAsync(BackupService.OneDriveFileName, Service().CreateZipAsync);

    private async Task<(BackupInfo? Backup, string? Error)> InspectOneDriveAsync()
    {
        var (path, error) = Service().FindOneDriveBackup();
        return path is null ? (null, error) : await Service().InspectAsync(path);
    }

    private async Task<(BackupInfo? Restored, string? Previous, string? Error)> RestoreFromOneDriveAsync()
    {
        var (path, error) = Service().FindOneDriveBackup();
        return path is null ? (null, null, error) : await Service().RestoreAsync(path);
    }

    private List<string> NamesIn(Stream zip)
    {
        using var archive = new ZipArchive(zip);
        Assert.Equal(["ahnenbaum.abdb", "ahnenbaum.abdb.md"], archive.Entries.Select(e => e.FullName));
        using (var description = new StreamReader(archive.Entries[1].Open()))
        {
            Assert.Equal(DatabaseDescription.Text, description.ReadToEnd());
        }

        var entry = archive.Entries[0];
        var path = Path.Combine(directory, $"{Guid.NewGuid()}.abdb");
        entry.ExtractToFile(path);
        using var db = new TestFactory(path).CreateDbContext();
        return db.People.OrderBy(p => p.Id).Select(p => p.FirstName).ToList();
    }

    [Fact]
    public async Task The_zip_holds_a_working_copy_of_the_database() =>
        Assert.Equal(["Max"], NamesIn(new MemoryStream(await Service().CreateZipAsync())));

    [Fact]
    public async Task Replaces_the_last_copy_in_OneDrive()
    {
        Directory.CreateDirectory(oneDrive);
        var path = await BackUpToOneDriveAsync();
        Assert.Equal(Path.Combine(oneDrive, "ahnenbaum.zip"), path);

        Add("Ann");
        await BackUpToOneDriveAsync();

        Assert.Equal([path!], Directory.GetFiles(oneDrive));
        using var file = File.OpenRead(path!);
        Assert.Equal(["Max", "Ann"], NamesIn(file));
    }

    [Fact]
    public async Task Without_a_OneDrive_folder_nothing_is_copied()
    {
        Assert.Null(await BackUpToOneDriveAsync());
        Assert.False(Directory.Exists(oneDrive));
    }

    [Fact]
    public async Task Other_exports_go_to_OneDrive_too_replacing_the_last_one()
    {
        Assert.Equal((null, "No OneDrive folder was found on this computer."), Service().FindOneDriveJson());
        Directory.CreateDirectory(oneDrive);
        Assert.Equal((null, "There is no JSON export in the OneDrive folder yet."), Service().FindOneDriveJson());

        var dumps = new JsonDumpService(factory);
        await Service().WriteToOneDriveAsync(BackupService.OneDriveJsonName, dumps.ExportAsync);
        Add("Ann");
        var path = await Service().WriteToOneDriveAsync(BackupService.OneDriveJsonName, dumps.ExportAsync);

        Assert.Equal((path, null), Service().FindOneDriveJson());
        Assert.Equal([path!], Directory.GetFiles(oneDrive));
        await using var file = File.OpenRead(path!);
        var (dump, error) = await JsonDumpService.ReadAsync(file);
        Assert.Null(error);
        Assert.Equal(2, dump!.People.Count);
    }

    [Fact]
    public async Task A_failed_export_keeps_the_last_file_in_OneDrive()
    {
        Directory.CreateDirectory(oneDrive);
        var path = await BackUpToOneDriveAsync();
        var before = await File.ReadAllBytesAsync(path!);

        await Assert.ThrowsAsync<IOException>(() =>
            Service().WriteToOneDriveAsync(BackupService.OneDriveFileName, () => throw new IOException("made up")));

        Assert.Equal([path!], Directory.GetFiles(oneDrive));
        Assert.Equal(before, await File.ReadAllBytesAsync(path!));
    }

    [Fact]
    public async Task Restores_a_backup_from_any_folder()
    {
        var zip = Path.Combine(directory, "my backup.zip");
        await File.WriteAllBytesAsync(zip, await Service().CreateZipAsync());
        Add("Ann");

        Assert.Equal(1, (await Service().InspectAsync(zip)).Backup?.People);
        var (_, _, error) = await Service().RestoreAsync(zip);

        Assert.Null(error);
        Assert.Equal(["Max"], Names());
        Assert.True(File.Exists(zip));
    }

    private List<string> Names(string? file = null)
    {
        using var db = (file is null ? factory : new TestFactory(Path.Combine(directory, file))).CreateDbContext();
        return db.People.OrderBy(p => p.Id).Select(p => p.FirstName).ToList();
    }

    [Fact]
    public async Task Restores_the_copy_and_keeps_the_database_of_now_under_a_new_name()
    {
        Directory.CreateDirectory(oneDrive);
        await BackUpToOneDriveAsync();
        Add("Ann");

        var (found, inspectError) = await InspectOneDriveAsync();
        Assert.Null(inspectError);
        Assert.Equal(1, found!.People);
        Assert.Equal(["Max", "Ann"], Names());

        // A connection that stays open, as in the running app, sees the restored data.
        using var open = factory.CreateDbContext();
        await open.Database.OpenConnectionAsync();
        Assert.Equal(2, open.People.Count());

        var (restored, previous, error) = await RestoreFromOneDriveAsync();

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
    public async Task Says_so_and_changes_nothing_while_another_program_uses_the_database()
    {
        Directory.CreateDirectory(oneDrive);
        await BackUpToOneDriveAsync();
        Add("Ann");
        using (var other = factory.CreateDbContext())
        {
            await other.Database.OpenConnectionAsync();
            await other.Database.ExecuteSqlRawAsync("BEGIN IMMEDIATE");
            var (restored, previous, error) = await RestoreFromOneDriveAsync();
            Assert.Equal((null, null), (restored, previous));
            Assert.StartsWith("The data could not be replaced", error, StringComparison.Ordinal);
        }

        Assert.Equal(["Max", "Ann"], Names());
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

        var (_, _, error) = await RestoreFromOneDriveAsync();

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
        using (var db = new TestFactory(newer).CreateDbContext())
        {
            DatabaseMigrator.Migrate(db);
            await db.Database.ExecuteSqlRawAsync("INSERT INTO __EFMigrationsHistory VALUES ('29990101000000_Future', '99.0.0')");
        }
        WriteZip("ahnenbaum.abdb", await File.ReadAllBytesAsync(newer));
        await Refused("The backup was made by a newer version of Ahnenbaum. Please update the app first.");

        async Task Refused(string expected)
        {
            Assert.Equal((null, expected), await InspectOneDriveAsync());
            Assert.Equal((null, null, expected), await RestoreFromOneDriveAsync());
            Assert.Equal(["Max"], Names());
            Assert.Empty(Directory.GetFiles(directory, "*.before-*"));
        }
    }

    [Fact]
    public async Task The_zip_holds_the_photos_and_restoring_brings_them_back()
    {
        Directory.CreateDirectory(oneDrive);
        var people = new PersonService(factory);
        Assert.Null(await people.SetPhotoAsync(1, TestJpeg.Small));
        await BackUpToOneDriveAsync();

        using (var archive = await ZipFile.OpenReadAsync(Path.Combine(oneDrive, BackupService.OneDriveFileName)))
        {
            var photo = Assert.Single(archive.Entries, e => e.FullName.StartsWith("images/", StringComparison.Ordinal));
            Assert.True(PhotoFiles.IsPhotoFileName(photo.Name));
        }

        Assert.Null(await people.SetPhotoAsync(1, [.. TestJpeg.Small, 9]));
        var (restored, _, error) = await RestoreFromOneDriveAsync();

        Assert.Null(error);
        Assert.Equal(1, restored!.Photos);
        Assert.Equal(TestJpeg.Small, (await people.GetMainPhotoAsync(1))?.Data);
        // The photo of before the restore stays for the copy kept of that database.
        Assert.Equal(2, Directory.GetFiles(Path.Combine(directory, PhotoFiles.FolderName), "*.jpg").Length);
    }

    [Fact]
    public async Task Restores_the_photo_of_the_backup_if_another_picture_has_its_name_now()
    {
        Directory.CreateDirectory(oneDrive);
        var people = new PersonService(factory);
        byte[] second = [.. TestJpeg.Small, 2];
        Assert.Null(await people.SetPhotosAsync(1, [new(null, TestJpeg.Small), new(null, second)]));
        // Right after each other, so that the next name is taken too.
        await using (var db = factory.CreateDbContext())
        {
            var photos = await db.Photos.OrderBy(p => p.Position).ToListAsync();
            var folder = Path.Combine(directory, PhotoFiles.FolderName);
            // Named after their times, as before the names of people.
            File.Move(Path.Combine(folder, photos[0].FileName), Path.Combine(folder, PhotoFiles.FileName(1, photos[0].UpdatedAt)));
            File.Move(Path.Combine(folder, photos[1].FileName), Path.Combine(folder, PhotoFiles.FileName(1, photos[0].UpdatedAt.AddTicks(1))), overwrite: true);
            (photos[0].SavedName, photos[1].SavedName) = (null, null);
            photos[1].UpdatedAt = photos[0].UpdatedAt.AddTicks(1);
            await db.SaveChangesAsync();
        }

        await BackUpToOneDriveAsync();
        var file = Path.Combine(directory, PhotoFiles.FolderName, PhotoFiles.FileName(1, (await people.GetPhotosAsync(1))[0].UpdatedAt));
        byte[] other = [.. TestJpeg.Small, 9];
        await File.WriteAllBytesAsync(file, other);

        // The second time the file written by the first one is used again.
        for (var i = 0; i < 2; i++)
        {
            Assert.Null((await RestoreFromOneDriveAsync()).Error);
            var restored = await people.GetPhotosAsync(1);
            Assert.Equal([TestJpeg.Small, second], await Task.WhenAll(restored.Select(async p => (await people.GetPhotoAsync(p.Id))!.Data)));
        }

        // Kept for the copies of the database from before.
        Assert.Equal(other, await File.ReadAllBytesAsync(file));
        Assert.Equal(3, Directory.GetFiles(Path.Combine(directory, PhotoFiles.FolderName)).Length);
    }

    [Fact]
    public async Task The_backup_holds_the_photos_of_marriages_too()
    {
        Directory.CreateDirectory(oneDrive);
        Add("Ann");
        var people = new PersonService(factory);
        var ann = (await people.GetAllAsync()).Single(p => p.FirstName == "Ann").Id;
        Assert.Null(await people.SetSpousesAsync(1, [ann]));
        var marriage = Assert.Single(await people.GetAllMarriagesAsync()).Id;
        Assert.Null(await people.SetMarriagePhotosAsync(marriage, [new(null, TestJpeg.Small)]));
        await BackUpToOneDriveAsync();

        var file = Assert.Single(Directory.GetFiles(Path.Combine(directory, PhotoFiles.FolderName)));
        File.Delete(file);
        Assert.Equal([new MissingPhoto("Max & Ann", $"marriage/{marriage}/edit")], await people.GetMissingPhotosAsync());
        var (restored, _, error) = await RestoreFromOneDriveAsync();

        Assert.Null(error);
        Assert.Equal(1, restored!.Photos);
        Assert.Equal(TestJpeg.Small, (await people.GetMarriagePhotoAsync(Assert.Single(await people.GetMarriagePhotosAsync(marriage)).Id))?.Data);
    }

    [Fact]
    public async Task Restores_backups_with_the_photos_inside_the_database()
    {
        Directory.CreateDirectory(oneDrive);
        var old = Path.Combine(Directory.CreateTempSubdirectory("ahnenbaum-old-").FullName, "ahnenbaum.abdb");
        try
        {
            using (var db = new TestFactory(old).CreateDbContext())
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

        var (restored, _, error) = await RestoreFromOneDriveAsync();

        Assert.Null(error);
        Assert.Equal(1, restored!.Photos);
        Assert.Equal(["Old"], Names());
        Assert.Equal(TestJpeg.Small, (await new PersonService(factory).GetMainPhotoAsync(1))?.Data);
    }

    [Fact]
    public async Task Restores_a_backup_without_a_missing_photo_and_names_the_person()
    {
        Directory.CreateDirectory(oneDrive);
        var people = new PersonService(factory);
        Assert.Null(await people.SetPhotoAsync(1, TestJpeg.Small));
        Assert.Empty(await people.GetMissingPhotosAsync());
        var file = Assert.Single(Directory.GetFiles(Path.Combine(directory, PhotoFiles.FolderName)));
        File.Move(file, file + ".away");

        Assert.Equal(["Max"], (await people.GetMissingPhotosAsync()).Select(m => m.Who));
        await BackUpToOneDriveAsync();
        Add("Ann");

        var (found, inspectError) = await InspectOneDriveAsync();
        Assert.Null(inspectError);
        Assert.Equal(["Max"], found!.WithMissingPhotos);
        var (_, _, error) = await RestoreFromOneDriveAsync();
        Assert.Null(error);
        Assert.Equal(["Max"], Names());

        // With the file next to the database of now, nothing is missing after a restore.
        File.Move(file + ".away", file);
        Assert.Empty((await InspectOneDriveAsync()).Backup!.WithMissingPhotos);
    }

    /// <summary>A backup with these photos of Max, each with its stored name and its picture.</summary>
    private async Task WriteZipWithPhotosAsync(params (string Name, byte[] Picture)[] photos)
    {
        var copy = Path.Combine(directory, $"{Guid.NewGuid()}.abdb");
        using (var db = TestFactory.Migrated(copy).CreateDbContext())
        {
            db.People.Add(new Person { Id = 1, FirstName = "Max" });
            db.Photos.AddRange(photos.Select((p, i) => new PersonPhoto { PersonId = 1, UpdatedAt = new DateTime(2026, 1, 1 + i), Position = i, SavedName = p.Name }));
            await db.SaveChangesAsync();
        }

        Directory.CreateDirectory(oneDrive);
        WriteZip("ahnenbaum.abdb", await File.ReadAllBytesAsync(copy));
        await using var archive = await ZipFile.OpenAsync(Path.Combine(oneDrive, BackupService.OneDriveFileName), ZipArchiveMode.Update);
        foreach (var (name, picture) in photos.Where(p => PhotoFiles.IsPhotoFileName(p.Name)))
        {
            await using var stream = await archive.CreateEntry($"images/{name}").OpenAsync();
            await stream.WriteAsync(picture);
        }
    }

    [Theory]
    [InlineData("../secret_file.jpg")]
    [InlineData("/secret_file.jpg")]
    [InlineData("secret.txt")]
    public async Task Refuses_a_backup_whose_photos_point_outside_their_folder(string name)
    {
        await WriteZipWithPhotosAsync((name, TestJpeg.Small));

        Assert.Equal((null, "The backup is damaged or not from Ahnenbaum."), await InspectOneDriveAsync());
        Assert.Equal((null, null, "The backup is damaged or not from Ahnenbaum."), await RestoreFromOneDriveAsync());
        Assert.Empty(Directory.GetFiles(directory, "*.before-*"));
    }

    [Fact]
    public async Task Restores_photos_from_Windows_whose_names_are_the_same_on_macOS()
    {
        byte[] second = [.. TestJpeg.Small, 2];
        await WriteZipWithPhotosAsync(("Hans_Strauß.jpg", TestJpeg.Small), ("Hans_Strauss.jpg", second));

        Assert.Null((await RestoreFromOneDriveAsync()).Error);

        var people = new PersonService(factory);
        Assert.Equal([TestJpeg.Small, second], await Task.WhenAll((await people.GetPhotosAsync(1)).Select(async p => (await people.GetPhotoAsync(p.Id))!.Data)));
    }

    private void WriteZip(string name, byte[] data)
    {
        var zip = Path.Combine(oneDrive, BackupService.OneDriveFileName);
        File.Delete(zip);
        using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        using var stream = archive.CreateEntry(name).Open();
        stream.Write(data);
    }
}
