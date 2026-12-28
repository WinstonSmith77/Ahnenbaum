using Ahnenbaum.Web.Data;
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
}
