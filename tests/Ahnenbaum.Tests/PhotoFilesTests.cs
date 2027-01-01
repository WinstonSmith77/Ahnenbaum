using Ahnenbaum.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class PhotoFilesTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-photos-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task Reads_only_the_start_of_a_photo_and_nothing_if_its_file_is_missing()
    {
        await File.WriteAllBytesAsync(Path.Combine(directory, "max.jpg"), [1, 2, 3]);

        Assert.Equal([1, 2], await PhotoFiles.ReadHeadAsync(directory, "max.jpg", 2));
        Assert.Equal([1, 2, 3], await PhotoFiles.ReadHeadAsync(directory, "max.jpg", 9));
        Assert.Null(await PhotoFiles.ReadHeadAsync(directory, "gone.jpg", 9));
    }

    [Theory]
    [InlineData("family.abdb")]
    [InlineData("family.sqlite")]
    [InlineData("family")]
    public void Keeps_the_photos_of_a_database_with_any_extension_and_of_its_copies(string name)
    {
        var path = Path.Combine(directory, name);
        var folder = Path.Combine(directory, PhotoFiles.FolderName);
        var (inCopy, now, unused) = (new DateTime(2026, 1, 1), new DateTime(2026, 1, 2), new DateTime(2026, 1, 3));
        foreach (var time in new[] { inCopy, now, unused })
        {
            PhotoFiles.Write(folder, 1, time, [0xFF, 0xD8, 0xFF, 0xE0]);
        }

        using (var db = new TestFactory(path).CreateDbContext())
        {
            DatabaseMigrator.Migrate(db);
            db.People.Add(new Person { Id = 1, FirstName = "Max" });
            var photo = new PersonPhoto { PersonId = 1, UpdatedAt = inCopy };
            db.Photos.Add(photo);
            db.SaveChanges();
            DatabaseMigrator.BackUp(db, "Test");
            photo.UpdatedAt = now;
            db.SaveChanges();
        }

        Assert.Equal(1, PhotoFiles.DeleteUnused(path));
        Assert.Equal(new[] { inCopy, now }.Select(t => PhotoFiles.FileName(1, t)).Order(), Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).Order());
    }

    [Theory]
    [InlineData("1, 'some day'")]
    [InlineData("NULL, NULL")]
    public void Deletes_nothing_if_a_database_next_to_it_has_other_values(string values)
    {
        var path = Path.Combine(directory, "family.abdb");
        var folder = Path.Combine(directory, PhotoFiles.FolderName);
        using (var db = new TestFactory(path).CreateDbContext())
        {
            DatabaseMigrator.Migrate(db);
        }

        PhotoFiles.Write(folder, 1, new DateTime(2026, 1, 1), [0xFF, 0xD8, 0xFF, 0xE0]);
        using (var other = new SqliteConnection($"Data Source={Path.Combine(directory, "other.db")};Pooling=False"))
        {
            other.Open();
            using var command = other.CreateCommand();
            command.CommandText = $"CREATE TABLE Photos (PersonId, UpdatedAt); INSERT INTO Photos VALUES ({values})";
            command.ExecuteNonQuery();
        }

        Assert.Equal(0, PhotoFiles.DeleteUnused(path));
        Assert.Single(Directory.GetFiles(folder));
    }

    [Fact]
    public void Goes_on_when_a_photo_cannot_be_deleted_and_removes_half_written_ones()
    {
        var path = Path.Combine(directory, "family.abdb");
        var folder = Path.Combine(directory, PhotoFiles.FolderName);
        TestFactory.Migrated(path);
        Assert.Equal(0, PhotoFiles.DeleteUnused(path));
        var photo = new DateTime(2026, 1, 1);
        PhotoFiles.Write(folder, 1, photo, [0xFF, 0xD8, 0xFF, 0xE0]);

        // Windows does not delete a file that another program has open; elsewhere only a folder without write access keeps its files.
        if (OperatingSystem.IsWindows())
        {
            using var open = File.Open(PhotoFiles.PathOf(folder, 1, photo), FileMode.Open, FileAccess.Read, FileShare.Read);
            Assert.Equal(0, PhotoFiles.DeleteUnused(path));
        }
        else
        {
            var mode = File.GetUnixFileMode(folder);
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            try
            {
                Assert.Equal(0, PhotoFiles.DeleteUnused(path));
            }
            finally
            {
                File.SetUnixFileMode(folder, mode);
            }
        }

        // The next start tries again.
        Assert.Single(Directory.GetFiles(folder));
        File.WriteAllText(Path.Combine(folder, "1-5.jpg.tmp"), "half");
        Assert.Equal(2, PhotoFiles.DeleteUnused(path));
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public void Keeps_the_photos_of_marriages()
    {
        var path = Path.Combine(directory, "family.abdb");
        var folder = Path.Combine(directory, PhotoFiles.FolderName);
        var (used, unused) = (new DateTime(2026, 1, 1), new DateTime(2026, 1, 2));
        Directory.CreateDirectory(folder);
        foreach (var time in new[] { used, unused })
        {
            File.WriteAllBytes(Path.Combine(folder, PhotoFiles.MarriageFileName(1, time)), [0xFF, 0xD8, 0xFF, 0xE0]);
        }

        using (var db = new TestFactory(path).CreateDbContext())
        {
            DatabaseMigrator.Migrate(db);
            db.Marriages.Add(new Marriage { Id = 1, Person1 = new Person { FirstName = "Max" }, Person2 = new Person { FirstName = "Ann" } });
            db.MarriagePhotos.Add(new MarriagePhoto { MarriageId = 1, UpdatedAt = used });
            db.SaveChanges();
        }

        Assert.Equal(1, PhotoFiles.DeleteUnused(path));
        Assert.Equal([PhotoFiles.MarriageFileName(1, used)], Directory.GetFiles(folder).Select(f => Path.GetFileName(f)));
    }

    [Fact]
    public void Leaves_no_files_next_to_the_copies_but_reads_changes_still_in_theirs()
    {
        // The signs have a meaning in the address of a file.
        var parent = Directory.CreateDirectory(Path.Combine(directory, "100 % #1")).FullName;
        var path = Path.Combine(parent, "family.abdb");
        var folder = Path.Combine(parent, PhotoFiles.FolderName);
        var (inCopy, inWal, unused) = (new DateTime(2026, 1, 1), new DateTime(2026, 1, 2), new DateTime(2026, 1, 3));
        foreach (var time in new[] { inCopy, inWal, unused })
        {
            PhotoFiles.Write(folder, 1, time, [0xFF, 0xD8, 0xFF, 0xE0]);
        }

        TestFactory.Migrated(Path.Combine(directory, "family.abdb"));
        File.Copy(Path.Combine(directory, "family.abdb"), path);
        Copy("family.before-Test.abdb", inCopy, crashed: false);
        Copy("family.before-Crash.abdb", inWal, crashed: true);

        Assert.Equal(1, PhotoFiles.DeleteUnused(path));
        Assert.Equal(new[] { inCopy, inWal }.Select(t => PhotoFiles.FileName(1, t)), Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).Order());
        Assert.Empty(Directory.GetFiles(parent, "family.before-Test.abdb-*"));

        // A crash leaves the last changes in the file ending in -wal.
        void Copy(string name, DateTime photo, bool crashed)
        {
            var source = Path.Combine(directory, name);
            File.Copy(Path.Combine(directory, "family.abdb"), source);
            using (var db = new TestFactory(source).CreateDbContext())
            {
                db.Database.OpenConnection();
                db.Database.ExecuteSqlRaw("PRAGMA journal_mode = 'wal'");
                db.People.Add(new Person { Id = 1, FirstName = "Max" });
                db.Photos.Add(new PersonPhoto { PersonId = 1, UpdatedAt = photo });
                db.SaveChanges();
                if (crashed)
                {
                    File.Copy(source, Path.Combine(parent, name));
                    File.Copy(source + "-wal", Path.Combine(parent, name + "-wal"));
                    return;
                }
            }

            File.Copy(source, Path.Combine(parent, name));
        }
    }

    [Fact]
    public void Deletes_no_files_of_the_user_in_the_folder_of_the_photos()
    {
        var path = Path.Combine(directory, "family.abdb");
        var folder = Directory.CreateDirectory(Path.Combine(directory, PhotoFiles.FolderName)).FullName;
        TestFactory.Migrated(path);
        string[] names = ["IMG_2296.jpg", "summer_holiday.jpg", "summer_holiday_2.jpg"];
        foreach (var name in names)
        {
            File.WriteAllBytes(Path.Combine(folder, name), [0xFF, 0xD8, 0xFF, 0xE0]);
        }

        Assert.Equal(0, PhotoFiles.DeleteUnused(path, ["Anna_Doe.jpg"]));
        Assert.Equal(names, Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Deletes_unused_files_named_after_its_people()
    {
        var path = Path.Combine(directory, "family.abdb");
        var folder = Directory.CreateDirectory(Path.Combine(directory, PhotoFiles.FolderName)).FullName;
        TestFactory.Migrated(path);
        foreach (var name in new[] { "Anna_Doe.jpg", "Anna_Doe_2.jpg", "Max_Roe_Anna_Doe.jpg" })
        {
            File.WriteAllBytes(Path.Combine(folder, name), [0xFF, 0xD8, 0xFF, 0xE0]);
        }

        Assert.Equal(3, PhotoFiles.DeleteUnused(path, ["Anna_Doe.jpg", "Max_Roe_Anna_Doe.jpg"]));
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Theory]
    [InlineData("Anna_Doe.jpg", "anna_doe.jpg")]
    [InlineData("Hans_Strauss.jpg", "Hans_Strauß.jpg")]
    [InlineData("J\u00FCrgen_Doe.jpg", "Ju\u0308rgen_Doe.jpg")]
    public void Keeps_a_used_file_whose_name_is_only_written_differently(string stored, string onDisk)
    {
        // Windows ignores the case, macOS also the other differences: they find it all the same, so the photo is shown.
        var path = Path.Combine(directory, "family.abdb");
        var folder = Directory.CreateDirectory(Path.Combine(directory, PhotoFiles.FolderName)).FullName;
        using (var db = TestFactory.Migrated(path).CreateDbContext())
        {
            db.People.Add(new Person { Id = 1, FirstName = "Anna" });
            db.Photos.Add(new PersonPhoto { PersonId = 1, SavedName = stored });
            db.SaveChanges();
        }

        File.WriteAllBytes(Path.Combine(folder, onDisk), [0xFF, 0xD8, 0xFF, 0xE0]);

        Assert.Equal(0, PhotoFiles.DeleteUnused(path, [onDisk]));
        Assert.Single(Directory.GetFiles(folder));
    }

    [Theory]
    [InlineData("17-639.jpg", true)]
    [InlineData("m17-639.jpg", true)]
    [InlineData("mm17-639.jpg", false)]
    [InlineData("m-639.jpg", false)]
    [InlineData("m.jpg", false)]
    [InlineData(".jpg", false)]
    [InlineData("../17-639.jpg", false)]
    [InlineData("Anna_Doe.jpg", true)]
    [InlineData("Anna_Doe_2.jpg", true)]
    [InlineData("../Anna_Doe.jpg", false)]
    [InlineData("holiday.jpg", false)]
    public void Knows_its_file_names(string name, bool expected) => Assert.Equal(expected, PhotoFiles.IsPhotoFileName(name));
}
