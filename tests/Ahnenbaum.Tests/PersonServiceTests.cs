using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class PersonServiceTests : IDisposable
{
    // In a folder of its own, as the photo files go next to the database.
    private readonly string path = Path.Combine(Directory.CreateTempSubdirectory("ahnenbaum-test-").FullName, "test.abdb");
    private readonly PersonService service;

    public PersonServiceTests()
    {
        var options = new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
        var factory = new Factory(options);
        using (var db = factory.CreateDbContext())
        {
            DatabaseMigrator.Migrate(db);
        }

        service = new PersonService(factory);
    }

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);

    private async Task<Person> Add(string firstName, int? father = null, int? mother = null)
    {
        var p = new Person { FirstName = firstName, LastNameId = await service.GetOrAddLastNameAsync("Doe"), FatherId = father, MotherId = mother };
        Assert.Null(await service.SaveAsync(p));
        return p;
    }

    [Fact]
    public async Task Knows_whether_anyone_is_recorded()
    {
        Assert.False(await service.AnyAsync());
        await service.SaveAsync(new Person { FirstName = "Max" });
        Assert.True(await service.AnyAsync());
    }

    [Fact]
    public async Task Saves_and_returns_ancestors()
    {
        var grandpa = await Add("Otto");
        var father = await Add("John", grandpa.Id);
        var child = await Add("Jane", father.Id);

        var ancestors = await service.GetAncestorsAsync(child.Id);

        Assert.Equal(["Jane", "John", "Otto"], ancestors.Select(a => a.Person.FirstName));
        Assert.Equal([1, 2, 4], ancestors.Select(a => a.Number));
    }

    [Fact]
    public async Task The_state_of_a_person_changes_with_everything_their_form_writes()
    {
        var john = await Add("John");
        var jane = await Add("Jane");
        var other = await Add("Otto");
        var state = await service.GetPersonStateAsync(john.Id);
        Assert.NotNull(state);
        Assert.Null(await service.GetPersonStateAsync(999));

        other.Notes = "Someone else";
        Assert.Null(await service.SaveAsync(other));
        Assert.Equal(state, await service.GetPersonStateAsync(john.Id));

        john.Notes = "Changed";
        await ChangesAsync(() => service.SaveAsync(john));
        await ChangesAsync(() => service.SetPhotosAsync(john.Id, [new(null, Jpeg)]));
        john.Sex = Sex.Male;
        await ChangesAsync(() => service.SaveAsync(john));
        await ChangesAsync(() => service.SetChildrenAsync(john.Id, Sex.Male, [other.Id]));
        await ChangesAsync(() => service.SetSpousesAsync(john.Id, [jane.Id]));

        // Also what is changed from the side of the spouse.
        var marriage = Assert.Single(await service.GetSpousesAsync(jane.Id)).Marriage;
        var ofMarriage = await service.GetMarriageStateAsync(marriage.Id);
        marriage.Date = "1875";
        await ChangesAsync(() => service.SaveMarriageAsync(marriage));
        Assert.NotEqual(ofMarriage, ofMarriage = await service.GetMarriageStateAsync(marriage.Id));
        await ChangesAsync(() => service.SetMarriagePhotosAsync(marriage.Id, [new(null, Jpeg)]));
        Assert.NotEqual(ofMarriage, await service.GetMarriageStateAsync(marriage.Id));
        Assert.Null(await service.GetMarriageStateAsync(999));

        async Task ChangesAsync(Func<Task<string?>> change)
        {
            Assert.Null(await change());
            var now = await service.GetPersonStateAsync(john.Id);
            Assert.NotEqual(state, now);
            state = now;
        }
    }

    [Fact]
    public async Task Prevents_descendant_as_parent()
    {
        var father = await Add("John");
        var child = await Add("Jane", father.Id);

        father.FatherId = child.Id;
        var error = await service.SaveAsync(father);

        Assert.NotNull(error);
        Assert.Null((await service.FindAsync(father.Id))!.FatherId);
        Assert.DoesNotContain(await service.GetPossibleParentsAsync(father.Id), p => p.Id == child.Id || p.Id == father.Id);
    }

    [Fact]
    public async Task Refuses_a_new_parent_of_the_wrong_sex_but_keeps_an_old_one()
    {
        var parent = await Add("Kim");
        var child = await Add("Jane", father: parent.Id);
        parent.Sex = Sex.Female;
        Assert.Null(await service.SaveAsync(parent));

        Assert.Null(await service.SaveAsync(child));
        Assert.Equal("A woman cannot be the father.", await service.SaveAsync(new Person { FirstName = "Max", FatherId = parent.Id }));

        parent.Sex = Sex.Male;
        Assert.Null(await service.SaveAsync(parent));
        Assert.Equal("A man cannot be the mother.", await service.SaveAsync(new Person { FirstName = "Max", MotherId = parent.Id }));
    }

    [Fact]
    public async Task Delete_clears_childrens_references()
    {
        var father = await Add("John");
        var child = await Add("Jane", father.Id);

        await service.DeleteAsync(father.Id);

        Assert.Null(await service.FindAsync(father.Id));
        Assert.Null((await service.FindAsync(child.Id))!.FatherId);
    }

    [Fact]
    public async Task Saves_marriage_and_lists_spouses_on_both_sides()
    {
        var john = await Add("John");
        var mary = await Add("Mary");

        var marriage = new Marriage { Person1Id = john.Id, Person2Id = mary.Id, Date = "1985", Place = "Springfield" };
        Assert.Null(await service.SaveMarriageAsync(marriage));

        var ofJohn = Assert.Single(await service.GetSpousesAsync(john.Id));
        var ofMary = Assert.Single(await service.GetSpousesAsync(mary.Id));
        Assert.Equal(mary.Id, ofJohn.Person.Id);
        Assert.Equal(john.Id, ofMary.Person.Id);
        Assert.Equal("Springfield", ofMary.Marriage.Place);
    }

    [Fact]
    public async Task Rejects_invalid_marriages()
    {
        var john = await Add("John");
        var mary = await Add("Mary");
        Assert.Null(await service.SaveMarriageAsync(new Marriage { Person1Id = john.Id, Person2Id = mary.Id }));

        Assert.NotNull(await service.SaveMarriageAsync(new Marriage { Person1Id = john.Id, Person2Id = john.Id }));
        Assert.NotNull(await service.SaveMarriageAsync(new Marriage { Person1Id = mary.Id, Person2Id = john.Id }));
        Assert.NotNull(await service.SaveMarriageAsync(new Marriage { Person1Id = john.Id, Person2Id = 999 }));
        Assert.DoesNotContain(await service.GetPossibleSpousesAsync(john.Id), p => p.Id == mary.Id || p.Id == john.Id);
    }

    [Fact]
    public async Task Deleting_a_person_removes_their_marriages()
    {
        var john = await Add("John");
        var mary = await Add("Mary");
        Assert.Null(await service.SaveMarriageAsync(new Marriage { Person1Id = john.Id, Person2Id = mary.Id }));

        await service.DeleteAsync(john.Id);

        Assert.Empty(await service.GetSpousesAsync(mary.Id));
        Assert.Empty(await service.GetAllMarriagesAsync());
    }

    [Fact]
    public async Task Names_nobody_has_any_more_are_deleted()
    {
        var john = new Person { FirstName = "John", LastNameId = await service.GetOrAddLastNameAsync("Deo"), BirthNameId = await service.GetOrAddLastNameAsync("Roe") };
        Assert.Null(await service.SaveAsync(john));
        var misspelled = john.LastNameId;

        john.LastNameId = await service.GetOrAddLastNameAsync("Doe");
        Assert.Null(await service.SaveAsync(john));
        await service.DeleteUnusedLastNamesAsync();
        Assert.Equal(["Doe", "Roe"], (await service.GetLastNamesAsync()).Select(n => n.Name));

        // Still chosen in a form opened before.
        Assert.Equal(PersonService.Outdated, await service.SaveAsync(new Person { FirstName = "Jane", LastNameId = misspelled }));

        await service.DeleteAsync(john.Id);
        Assert.Empty(await service.GetLastNamesAsync());
    }

    [Fact]
    public async Task Equally_frequent_last_names_are_in_alphabetical_order_with_umlauts()
    {
        foreach (var name in new[] { "Zander", "Özil", "Adam", "Äcker" })
        {
            await service.GetOrAddLastNameAsync(name);
        }

        Assert.Equal(new[] { "Zander", "Özil", "Adam", "Äcker" }.Order(StringComparer.CurrentCultureIgnoreCase), (await service.GetLastNamesAsync()).Select(n => n.Name));
        Assert.NotEqual("Özil", (await service.GetLastNamesAsync())[^1].Name);
    }

    [Fact]
    public async Task The_most_frequent_last_names_come_first()
    {
        var (adam, doe, roe) = (await service.GetOrAddLastNameAsync("Adam"), await service.GetOrAddLastNameAsync("Doe"), await service.GetOrAddLastNameAsync("Roe"));
        Assert.Null(await service.SaveAsync(new Person { FirstName = "John", LastNameId = doe }));
        Assert.Null(await service.SaveAsync(new Person { FirstName = "Jane", LastNameId = doe, BirthNameId = roe }));
        Assert.Null(await service.SaveAsync(new Person { FirstName = "Mary", LastNameId = roe }));
        Assert.Null(await service.SaveAsync(new Person { FirstName = "Richard", LastNameId = roe }));
        Assert.Null(await service.SaveAsync(new Person { FirstName = "Anna", LastNameId = adam }));

        // Birth names count too.
        Assert.Equal(["Roe", "Doe", "Adam"], (await service.GetLastNamesAsync()).Select(n => n.Name));
    }

    [Fact]
    public async Task Last_names_are_shared_and_matched_ignoring_case()
    {
        var first = await service.GetOrAddLastNameAsync("van der Berg");
        var second = await service.GetOrAddLastNameAsync("  Van  der berg ");

        Assert.NotNull(first);
        Assert.Equal(first, second);
        Assert.Null(await service.GetOrAddLastNameAsync("   "));
        Assert.Equal(["van der Berg"], (await service.GetLastNamesAsync()).Select(n => n.Name));
    }

    [Fact]
    public async Task Places_of_births_deaths_and_marriages_are_listed_once_and_the_most_frequent_first()
    {
        Assert.Empty(await service.GetPlacesAsync());
        var max = new Person { FirstName = "Max", BirthPlace = "Springfield", DeathPlace = " Ogdenville " };
        var mary = new Person { FirstName = "Mary", BirthPlace = "Springfield", DeathPlace = " " };
        Assert.Null(await service.SaveAsync(max));
        Assert.Null(await service.SaveAsync(mary));
        Assert.Null(await service.SaveMarriageAsync(new Marriage { Person1Id = max.Id, Person2Id = mary.Id, Place = "Shelbyville" }));

        // Springfield twice, the others once.
        Assert.Equal(["Springfield", "Ogdenville", "Shelbyville"], await service.GetPlacesAsync());
    }

    [Fact]
    public async Task People_are_loaded_with_their_names()
    {
        var mary = new Person
        {
            FirstName = "Mary",
            LastNameId = await service.GetOrAddLastNameAsync("Smith"),
            BirthNameId = await service.GetOrAddLastNameAsync("Doe"),
        };
        Assert.Null(await service.SaveAsync(mary));

        var loaded = (await service.FindAsync(mary.Id))!;
        Assert.Equal("Mary Smith", loaded.FullName);
        Assert.Equal("Doe", loaded.BirthName!.Name);
        Assert.Equal("Mary Smith", (await service.GetAllAsync()).Single().FullName);
    }

    [Fact]
    public async Task Sets_children_by_sex_and_unlinks_removed_ones()
    {
        var father = await Add("John");
        father.Sex = Sex.Male;
        Assert.Null(await service.SaveAsync(father));
        var anna = await Add("Anna");
        var ben = await Add("Ben", father.Id);

        Assert.Null(await service.SetChildrenAsync(father.Id, Sex.Male, [anna.Id]));

        Assert.Equal(father.Id, (await service.FindAsync(anna.Id))!.FatherId);
        Assert.Null((await service.FindAsync(ben.Id))!.FatherId);
        Assert.Equal(["Anna"], (await service.GetChildrenAsync(father.Id)).Select(c => c.FirstName));
    }

    [Fact]
    public async Task Children_follow_when_the_sex_of_a_parent_changes()
    {
        var parent = await Add("John");
        var other = await Add("Mary");
        var anna = await Add("Anna", father: parent.Id);
        var ben = await Add("Ben", father: parent.Id, mother: other.Id);

        // Ben has a mother already, so nothing changes.
        Assert.Equal("A selected child already has a mother.", await service.SetChildrenAsync(parent.Id, Sex.Female, [anna.Id, ben.Id]));
        Assert.Equal(parent.Id, (await service.FindAsync(anna.Id))!.FatherId);

        Assert.Null(await service.SetChildrenAsync(parent.Id, Sex.Female, [anna.Id]));
        var moved = (await service.FindAsync(anna.Id))!;
        Assert.Null(moved.FatherId);
        Assert.Equal(parent.Id, moved.MotherId);
        Assert.Null((await service.FindAsync(ben.Id))!.FatherId);

        Assert.Null(await service.SetChildrenAsync(parent.Id, Sex.Unknown, [anna.Id]));
        Assert.Equal(parent.Id, (await service.FindAsync(anna.Id))!.MotherId);
    }

    [Fact]
    public async Task Refuses_to_save_what_was_deleted_in_another_tab()
    {
        var john = await Add("John");
        var jane = await Add("Jane");
        var marriage = new Marriage { Person1Id = john.Id, Person2Id = jane.Id };
        Assert.Null(await service.SaveMarriageAsync(marriage));
        await service.DeleteMarriageAsync(marriage.Id);
        Assert.Equal("This marriage or person does not exist.", await service.SaveMarriageAsync(marriage));
        await service.DeleteAsync(john.Id);
        Assert.Equal("This person does not exist.", await service.SaveAsync(john));
    }

    [Fact]
    public async Task Takes_only_names_that_an_import_accepts()
    {
        Assert.Equal(await service.GetOrAddLastNameAsync("Müller"), await service.GetOrAddLastNameAsync("MÜLLER"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetOrAddLastNameAsync(new string('x', LastName.MaxNameLength + 1)));
        Assert.Equal("The first names are too long (at most 200 characters).",
            await service.SaveAsync(new Person { FirstNames = [new string('x', 150), new string('y', 150)] }));
    }

    [Fact]
    public void Keeps_the_dates_of_several_photos_of_a_person()
    {
        var cache = new PhotoDateCache();
        var time = DateTime.UtcNow;
        cache.Set(PhotoFiles.FileName(1, time), new DateOnly(1985, 7, 14));
        cache.Set(PhotoFiles.FileName(1, time.AddTicks(1)), null);
        Assert.True(cache.TryGet(PhotoFiles.FileName(1, time), out var first));
        Assert.Equal(new DateOnly(1985, 7, 14), first);
        Assert.True(cache.TryGet(PhotoFiles.FileName(1, time.AddTicks(1)), out _));
        Assert.False(cache.TryGet(PhotoFiles.FileName(2, time), out _));
    }

    [Fact]
    public async Task Rejects_invalid_children()
    {
        var grandpa = await Add("Otto");
        var father = await Add("John", grandpa.Id);
        var other = await Add("Paul");
        var child = await Add("Jane", other.Id);

        Assert.NotNull(await service.SetChildrenAsync(father.Id, Sex.Unknown, [child.Id]));
        Assert.NotNull(await service.SetChildrenAsync(father.Id, Sex.Male, [grandpa.Id]));
        Assert.NotNull(await service.SetChildrenAsync(father.Id, Sex.Male, [child.Id]));
        Assert.NotNull(await service.SetChildrenAsync(father.Id, Sex.Male, [999]));
        Assert.DoesNotContain(PersonService.PossibleChildren(await service.GetAllAsync(), father.Id), p => p.Id == grandpa.Id || p.Id == father.Id);
        Assert.Equal(other.Id, (await service.FindAsync(child.Id))!.FatherId);
    }

    [Fact]
    public async Task Sets_spouses_keeping_existing_marriages()
    {
        var john = await Add("John");
        var mary = await Add("Mary");
        var ann = await Add("Ann");
        var kate = await Add("Kate");
        Assert.Null(await service.SaveMarriageAsync(new Marriage { Person1Id = mary.Id, Person2Id = john.Id, Date = "1985" }));
        Assert.Null(await service.SaveMarriageAsync(new Marriage { Person1Id = john.Id, Person2Id = ann.Id }));

        Assert.Null(await service.SetSpousesAsync(john.Id, [mary.Id, kate.Id]));

        var spouses = await service.GetSpousesAsync(john.Id);
        Assert.Equal(["Kate", "Mary"], spouses.Select(s => s.Person.FirstName).Order());
        Assert.Equal("1985", spouses.Single(s => s.Person.Id == mary.Id).Marriage.Date);
        Assert.Empty(await service.GetSpousesAsync(ann.Id));
        Assert.NotNull(await service.SetSpousesAsync(john.Id, [john.Id]));
    }

    [Fact]
    public async Task Stores_dates_in_one_format_and_refuses_unclear_ones()
    {
        var john = new Person { FirstName = "John", BirthDate = "12. März 1850", DeathDate = "um 1910" };
        Assert.Null(await service.SaveAsync(john));
        var stored = (await service.FindAsync(john.Id))!;
        Assert.Equal(("12 MAR 1850", "ABT 1910"), (stored.BirthDate, stored.DeathDate));

        stored.BirthDate = "spring 1850";
        Assert.NotNull(await service.SaveAsync(stored));

        var mary = await Add("Mary");
        var marriage = new Marriage { Person1Id = john.Id, Person2Id = mary.Id, Date = "03/12/1875" };
        Assert.NotNull(await service.SaveMarriageAsync(marriage));
        marriage.Date = "between 1870 and 1875";
        Assert.Null(await service.SaveMarriageAsync(marriage));
        Assert.Equal("BET 1870 AND 1875", (await service.FindMarriageAsync(marriage.Id))!.Date);
    }

    [Fact]
    public async Task Keeps_an_old_unclear_date_until_it_is_changed_and_lists_it()
    {
        var john = await Add("John");
        await using (var db = new Factory(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options).CreateDbContext())
        {
            await db.People.Where(p => p.Id == john.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.BirthDate, "spring 1850"));
        }

        var stored = (await service.FindAsync(john.Id))!;
        stored.Notes = "Farmer";
        Assert.Null(await service.SaveAsync(stored));

        var unclear = Assert.Single(await service.GetUnclearDatesAsync());
        Assert.Equal(("John Doe", "Date of birth", "spring 1850"), (unclear.Who, unclear.Field, unclear.Value));
    }

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0xFF, 0xD9];

    [Fact]
    public async Task Stores_replaces_and_removes_a_photo()
    {
        var john = await Add("John");
        Assert.Empty(await service.GetPhotosAsync(john.Id));

        Assert.Null(await service.SetPhotoAsync(john.Id, Jpeg));
        Assert.Equal(Jpeg, (await service.GetMainPhotoAsync(john.Id))!.Data);
        var first = Assert.Single(await service.GetPhotosAsync(john.Id));

        byte[] other = [.. Jpeg, 0x00];
        Assert.Null(await service.SetPhotoAsync(john.Id, other));
        Assert.Equal(other, (await service.GetMainPhotoAsync(john.Id))!.Data);
        Assert.True(Assert.Single(await service.GetPhotosAsync(john.Id)).UpdatedAt >= first.UpdatedAt);

        Assert.Null(await service.SetPhotoAsync(john.Id, null));
        Assert.Null(await service.GetMainPhotoAsync(john.Id));
    }

    [Fact]
    public async Task Keeps_several_photos_in_their_order()
    {
        var john = await Add("John");
        byte[] a = [.. Jpeg, 1], b = [.. Jpeg, 2], c = [.. Jpeg, 3];
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(null, a), new(null, b), new(null, a)]));

        var saved = await service.GetPhotosAsync(john.Id);
        Assert.Equal(3, saved.Count);
        Assert.Equal(3, saved.Select(p => p.UpdatedAt).Distinct().Count());
        Assert.Equal([a, b, a], await Task.WhenAll(saved.Select(async p => (await service.GetPhotoAsync(p.Id))!.Data)));

        // The last one becomes the main photo, the first one is removed, a new one is added in between.
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(saved[2].Id, null), new(null, c), new(saved[1].Id, null)]));

        var now = await service.GetPhotosAsync(john.Id);
        Assert.Equal(saved[2].Id, now[0].Id);
        Assert.Equal(saved[1].Id, now[2].Id);
        Assert.Equal(c, (await service.GetPhotoAsync(now[1].Id))!.Data);
        Assert.Null(await service.GetPhotoAsync(saved[0].Id));
        Assert.Equal(saved[2].Id, (await service.GetPhotosOfAllAsync())[john.Id][0].Id);
    }

    [Fact]
    public async Task Ignores_photos_of_someone_else()
    {
        var john = await Add("John");
        var jane = await Add("Jane");
        Assert.Null(await service.SetPhotoAsync(jane.Id, Jpeg));
        var janes = Assert.Single(await service.GetPhotosAsync(jane.Id));

        Assert.Null(await service.SetPhotosAsync(john.Id, [new(janes.Id, null)]));

        Assert.Empty(await service.GetPhotosAsync(john.Id));
        Assert.Single(await service.GetPhotosAsync(jane.Id));
    }

    [Fact]
    public async Task Refuses_photos_that_are_not_JPEG_or_too_large()
    {
        var john = await Add("John");

        Assert.NotNull(await service.SetPhotoAsync(john.Id, "\x89PNG\r\n"u8.ToArray()));
        var large = new byte[PersonService.MaxPhotoBytes + 1];
        Jpeg.CopyTo(large, 0);
        Assert.NotNull(await service.SetPhotoAsync(john.Id, large));
        Assert.NotNull(await service.SetPhotosAsync(john.Id, [new(null, Jpeg), new(null, large)]));
        Assert.NotNull(await service.SetPhotoAsync(999, Jpeg));
        Assert.Empty(await service.GetPhotosAsync(john.Id));
    }

    [Fact]
    public async Task Lists_the_photos_of_everyone_with_photos()
    {
        var john = await Add("John");
        var jane = await Add("Jane");
        Assert.Null(await service.SetPhotosAsync(jane.Id, [new(null, Jpeg), new(null, [.. Jpeg, 1])]));

        var all = await service.GetPhotosOfAllAsync();

        Assert.Equal([jane.Id], all.Keys);
        Assert.Equal(2, all[jane.Id].Count);
        Assert.Equal(await service.GetPhotosAsync(jane.Id), all[jane.Id]);
        Assert.False(all.ContainsKey(john.Id));
    }

    [Fact]
    public async Task Deleting_a_person_deletes_their_photos()
    {
        var john = await Add("John");
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(null, Jpeg), new(null, Jpeg)]));
        var ids = (await service.GetPhotosAsync(john.Id)).Select(p => p.Id).ToList();

        await service.DeleteAsync(john.Id);

        Assert.Empty(await service.GetPhotosAsync(john.Id));
        Assert.Null(await service.GetPhotoAsync(ids[0]));
    }

    [Fact]
    public async Task Knows_when_photos_were_taken()
    {
        var john = await Add("John");
        var jane = await Add("Jane");
        // Larger than the part that is read.
        byte[] dated = [.. JpegDateTests.Jpeg(true, (0x9003, "1985:07:14 12:30:00")), .. new byte[JpegDate.HeadBytes]];
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(null, dated), new(null, Jpeg)]));
        Assert.Null(await service.SetPhotoAsync(jane.Id, Jpeg));

        var date = new DateOnly(1985, 7, 14);
        Assert.Equal([date, null], (await service.GetPhotosAsync(john.Id)).Select(p => p.Created));
        Assert.Equal(date, (await service.GetPhotosOfAllAsync())[john.Id][0].Created);
        Assert.Null((await service.GetPhotosOfAllAsync())[jane.Id][0].Created);
    }

    [Fact]
    public async Task Reads_what_the_photo_files_say_about_themselves()
    {
        var john = await Add("John");
        var camera = JpegMetadataTests.Jpeg(true, (640, 480), new() { [0x0110] = "Made-up Cam" }, new() { [0x9003] = "1985:07:14 12:30:00" });
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(null, camera), new(null, Jpeg)]));
        var photos = await service.GetPhotosAsync(john.Id);

        var details = await service.GetPhotoDetailsAsync(john.Id);

        Assert.Equal(camera.Length, details[photos[0].Id].Bytes);
        Assert.Equal(("Made-up Cam", 640, 480), (details[photos[0].Id].Metadata.Camera, details[photos[0].Id].Metadata.Width, details[photos[0].Id].Metadata.Height));
        Assert.False(details[photos[1].Id].Metadata.HasExif);
        Assert.Empty(await service.GetPhotoDetailsAsync(999));
    }

    [Fact]
    public async Task Reads_the_date_again_when_the_photo_is_replaced()
    {
        var john = await Add("John");
        Assert.Null(await service.SetPhotoAsync(john.Id, JpegDateTests.Jpeg(true, (0x9003, "1985:07:14 12:30:00"))));
        Assert.Equal(new DateOnly(1985, 7, 14), (await service.GetPhotosOfAllAsync())[john.Id][0].Created);

        Assert.Null(await service.SetPhotoAsync(john.Id, JpegDateTests.Jpeg(true, (0x9003, "1990:01:02 08:00:00"))));
        Assert.Equal(new DateOnly(1990, 1, 2), (await service.GetPhotosOfAllAsync())[john.Id][0].Created);

        Assert.Null(await service.SetPhotoAsync(john.Id, Jpeg));
        Assert.Null((await service.GetPhotosOfAllAsync())[john.Id][0].Created);
    }

    private sealed class Factory(DbContextOptions<FamilyTreeDbContext> options) : IDbContextFactory<FamilyTreeDbContext>
    {
        public FamilyTreeDbContext CreateDbContext() => new(options);
    }
}
