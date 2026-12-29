using Ahnenbaum.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class PhotoFilesTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-photos-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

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

        using (var db = new FamilyTreeDbContext(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options))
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
        using (var db = new FamilyTreeDbContext(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options))
        {
            DatabaseMigrator.Migrate(db);
        }

        PhotoFiles.Write(folder, 1, new DateTime(2026, 1, 1), [0xFF, 0xD8, 0xFF, 0xE0]);
        using (var other = new SqliteConnection($"Data Source={Path.Combine(directory, "other.db")};Pooling=False"))
        {
            other.Open();
            using var command = other.CreateCommand();
#pragma warning disable CA2100 // Only the texts above.
            command.CommandText = $"CREATE TABLE Photos (PersonId, UpdatedAt); INSERT INTO Photos VALUES ({values})";
#pragma warning restore CA2100
            command.ExecuteNonQuery();
        }

        Assert.Equal(0, PhotoFiles.DeleteUnused(path));
        Assert.Single(Directory.GetFiles(folder));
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

        using (var db = new FamilyTreeDbContext(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options))
        {
            DatabaseMigrator.Migrate(db);
            db.Marriages.Add(new Marriage { Id = 1, Person1 = new Person { FirstName = "Max" }, Person2 = new Person { FirstName = "Ann" } });
            db.MarriagePhotos.Add(new MarriagePhoto { MarriageId = 1, UpdatedAt = used });
            db.SaveChanges();
        }

        Assert.Equal(1, PhotoFiles.DeleteUnused(path));
        Assert.Equal([PhotoFiles.MarriageFileName(1, used)], Directory.GetFiles(folder).Select(f => Path.GetFileName(f)));
    }

    [Theory]
    [InlineData("17-639.jpg", true)]
    [InlineData("m17-639.jpg", true)]
    [InlineData("mm17-639.jpg", false)]
    [InlineData("m-639.jpg", false)]
    [InlineData("m.jpg", false)]
    [InlineData(".jpg", false)]
    [InlineData("../17-639.jpg", false)]
    public void Knows_its_file_names(string name, bool expected) => Assert.Equal(expected, PhotoFiles.IsPhotoFileName(name));
}
