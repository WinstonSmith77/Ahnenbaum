using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Tests;

public sealed class PhotoNamesTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task Names_old_photos_after_their_people_and_follows_a_new_name()
    {
        var folder = Path.Combine(directory, PhotoFiles.FolderName);
        var (first, second) = (new DateTime(2026, 1, 1), new DateTime(2026, 1, 2));
        await PhotoFiles.WriteAsync(folder, PhotoFiles.FileName(1, first), [0xFF, 0xD8, 0xFF, 1]);
        await PhotoFiles.WriteAsync(folder, PhotoFiles.FileName(1, second), [0xFF, 0xD8, 0xFF, 2]);
        using var db = new TestFactory(Path.Combine(directory, "family.abdb")).CreateDbContext();
        DatabaseMigrator.Migrate(db);
        var person = new Person { Id = 1, FirstNames = ["Anna", "Maria"], MainFirstName = "Maria", LastName = new LastName { Name = "Doe" } };
        db.People.Add(person);
        db.Photos.Add(new PersonPhoto { PersonId = 1, UpdatedAt = first, Position = 0 });
        db.Photos.Add(new PersonPhoto { PersonId = 1, UpdatedAt = second, Position = 1 });
        await db.SaveChangesAsync();

        Assert.Equal(2, await PhotoNames.ApplyAsync(db));
        Assert.Equal(["Maria_Doe.jpg", "Maria_Doe_2.jpg"], db.Photos.OrderBy(p => p.Position).Select(p => p.SavedName));
        Assert.Equal([0xFF, 0xD8, 0xFF, 2], await File.ReadAllBytesAsync(Path.Combine(folder, "Maria_Doe_2.jpg")));
        Assert.Equal(0, await PhotoNames.ApplyAsync(db));

        person.MainFirstName = null;
        await db.SaveChangesAsync();
        Assert.Equal(2, await PhotoNames.ApplyAsync(db));
        Assert.Equal(["Anna_Doe.jpg", "Anna_Doe_2.jpg"], db.Photos.OrderBy(p => p.Position).Select(p => p.SavedName));
    }

    [Fact]
    public async Task A_file_that_cannot_be_copied_keeps_its_name()
    {
        var folder = Path.Combine(directory, PhotoFiles.FolderName);
        var time = new DateTime(2026, 1, 1);
        await PhotoFiles.WriteAsync(folder, PhotoFiles.FileName(1, time), [0xFF, 0xD8, 0xFF, 1]);
        using var db = new TestFactory(Path.Combine(directory, "family.abdb")).CreateDbContext();
        DatabaseMigrator.Migrate(db);
        db.People.Add(new Person { Id = 1, FirstName = "Anna", LastName = new LastName { Name = "Doe" } });
        db.Photos.Add(new PersonPhoto { PersonId = 1, UpdatedAt = time });
        await db.SaveChangesAsync();

        // A folder in the way of the copy stops it on every system.
        Directory.CreateDirectory(Path.Combine(folder, "Anna_Doe.jpg.tmp"));

        Assert.Equal(0, await PhotoNames.ApplyAsync(db));
        Assert.Null(db.Photos.Single().SavedName);
    }

    [Theory]
    [InlineData(null, null, "Unknown_Unknown")]
    [InlineData("Anna Lena", "van Doe", "Anna_Lena_van_Doe")]
    [InlineData("A/n:na?", "..", "Anna_Unknown")]
    public void Leaves_out_what_a_file_name_cannot_have(string? first, string? last, string expected) => Assert.Equal(expected, PhotoNames.Of(
        new Person { FirstNames = first is null ? [] : [first], LastName = last is null ? null : new LastName { Name = last } }));
}
