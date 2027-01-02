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

    /// <summary>The new name runs into the extension of the file, which once kept the app from starting.</summary>
    [Theory]
    [InlineData("Doe.j")]
    [InlineData("Doe.jpg")]
    public async Task A_new_name_that_looks_like_the_old_file_name_is_followed(string lastName)
    {
        var folder = Path.Combine(directory, PhotoFiles.FolderName);
        await PhotoFiles.WriteAsync(folder, "Anna_Doe.jpg", [0xFF, 0xD8, 0xFF, 1]);
        using var db = TestFactory.Migrated(Path.Combine(directory, "family.abdb")).CreateDbContext();
        db.People.Add(new Person { Id = 1, FirstName = "Anna", LastName = new LastName { Name = lastName } });
        db.Photos.Add(new PersonPhoto { PersonId = 1, SavedName = "Anna_Doe.jpg" });
        await db.SaveChangesAsync();

        Assert.Equal(1, await PhotoNames.ApplyAsync(db));
        Assert.Equal($"Anna_{lastName}.jpg", db.Photos.Single().SavedName);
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

    /// <summary>macOS takes these names for the same file: "ß" and "ss", and an umlaut in one or in two signs.</summary>
    [Theory]
    [InlineData("Hans_Strauß.jpg", "Hans_Strauss")]
    [InlineData("Hans_Strauss.jpg", "Hans_STRAUẞ")]
    [InlineData("J\u00FCrgen_Doe.jpg", "Ju\u0308rgen_Doe")]
    public void A_name_is_taken_by_a_file_that_macOS_takes_for_the_same(string existing, string name)
    {
        File.WriteAllBytes(Path.Combine(directory, existing), [0xFF, 0xD8, 0xFF]);

        Assert.Equal($"{name}_2.jpg", PhotoNames.Free(directory, name));
    }

    [Fact]
    public async Task A_corrected_sharp_s_loses_no_photo()
    {
        var path = Path.Combine(directory, "family.abdb");
        var folder = Path.Combine(directory, PhotoFiles.FolderName);
        byte[] picture = [0xFF, 0xD8, 0xFF, 1];
        await PhotoFiles.WriteAsync(folder, "Hans_Strauß.jpg", picture);
        using var db = TestFactory.Migrated(path).CreateDbContext();
        db.People.Add(new Person { Id = 1, FirstName = "Hans", LastName = new LastName { Name = "Strauss" } });
        db.Photos.Add(new PersonPhoto { PersonId = 1, SavedName = "Hans_Strauß.jpg" });
        await db.SaveChangesAsync();

        // As at a start of the app.
        var before = PhotoFiles.NamesUsedBy(path);
        await PhotoNames.ApplyAsync(db);
        PhotoFiles.DeleteUnused(path, [.. before, .. await PhotoNames.AllAsync(db)]);

        Assert.Equal(picture, await PhotoFiles.ReadAsync(folder, db.Photos.Single().FileName));
    }

    [Fact]
    public void A_long_name_is_not_cut_within_a_sign()
    {
        var name = PhotoNames.Of(new Person { FirstNames = [new string('a', 49) + "\U0001D50A"] });

        Assert.Equal(new string('a', 49) + "_Unknown", name);
    }

    [Theory]
    [InlineData(null, null, "Unknown_Unknown")]
    [InlineData("Anna Lena", "van Doe", "Anna_Lena_van_Doe")]
    [InlineData("A/n:na?", "..", "Anna_Unknown")]
    public void Leaves_out_what_a_file_name_cannot_have(string? first, string? last, string expected) => Assert.Equal(expected, PhotoNames.Of(
        new Person { FirstNames = first is null ? [] : [first], LastName = last is null ? null : new LastName { Name = last } }));
}
