using System.Data.Common;
using System.Text;
using System.Text.Json;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class JsonDumpTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-dump-").FullName;
    private readonly (PersonService People, JsonDumpService Dumps) source;
    private readonly (PersonService People, JsonDumpService Dumps) target;

    public JsonDumpTests()
    {
        source = Open("source.abdb");
        target = Open("target.abdb");
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private (PersonService, JsonDumpService) Open(string file)
    {
        var factory = TestFactory.Migrated(Path.Combine(directory, file));
        return (new PersonService(factory), new JsonDumpService(factory));
    }

    private static async Task<Person> Add(PersonService people, string firstName, string? lastName = "Doe",
        Sex sex = Sex.Unknown, int? father = null, int? mother = null)
    {
        var p = new Person
        {
            FirstName = firstName, LastNameId = await people.GetOrAddLastNameAsync(lastName),
            Sex = sex, FatherId = father, MotherId = mother, BirthDate = "ABT 1850", BirthPlace = "Springfield",
        };
        Assert.Null(await people.SaveAsync(p));
        return p;
    }

    private static async Task<JsonDump?> Read(byte[] json)
    {
        var (dump, error) = await JsonDumpService.ReadAsync(new MemoryStream(json));
        Assert.Null(error);
        return dump;
    }

    private static async Task<string?> ReadError(string json) =>
        (await JsonDumpService.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(json)))).Error;

    [Fact]
    public async Task Export_and_import_keep_everything()
    {
        // The child is entered before its parents, so ids do not follow the generations.
        var child = await Add(source.People, "Jane");
        var father = await Add(source.People, "John", sex: Sex.Male);
        var mother = await Add(source.People, "Mary", "Smith", Sex.Female);
        child.FatherId = father.Id;
        child.MotherId = mother.Id;
        child.BirthNameId = await source.People.GetOrAddLastNameAsync("Miller");
        child.Notes = "Made-up person";
        Assert.Null(await source.People.SaveAsync(child));
        Assert.Null(await source.People.SetSpousesAsync(father.Id, [mother.Id]));
        Assert.Null(await source.People.SetPhotoAsync(child.Id, TestJpeg.Small));

        var dump = await Read(await source.Dumps.ExportAsync());
        await Add(target.People, "Someone else", "Other");
        await target.Dumps.ImportAsync(dump!);

        var people = await target.People.GetAllAsync();
        Assert.Equal(["Jane", "John", "Mary"], people.Select(p => p.FirstName).Order());
        var jane = people.Single(p => p.FirstName == "Jane");
        var john = people.Single(p => p.FirstName == "John");
        var mary = people.Single(p => p.FirstName == "Mary");
        Assert.Equal((john.Id, mary.Id), (jane.FatherId, jane.MotherId));
        Assert.Equal("Jane Doe", jane.FullName);
        Assert.Equal("Miller", jane.BirthName?.Name);
        Assert.Equal(("ABT 1850", "Springfield", "Made-up person"), (jane.BirthDate, jane.BirthPlace, jane.Notes));
        Assert.Equal(Sex.Female, people.Single(p => p.FirstName == "Mary").Sex);
        Assert.Equal(["Doe", "Miller", "Smith"], (await target.People.GetLastNamesAsync()).Select(n => n.Name).Order());
        Assert.Equal(mary.Id, Assert.Single(await target.People.GetSpousesAsync(john.Id)).Person.Id);
        Assert.Equal(TestJpeg.Small, (await target.People.GetMainPhotoAsync(jane.Id))?.Data);
        var photo = Assert.Single(dump!.Photos);
        Assert.Equal(DateTimeKind.Utc, photo.UpdatedAt.Kind);
        Assert.Equal(photo.UpdatedAt, Assert.Single((await target.Dumps.CreateAsync()).Photos).UpdatedAt);

        // New people get new ids after the imported ones.
        var added = await Add(target.People, "New");
        Assert.True(added.Id > people.Max(p => p.Id));
    }

    [Fact]
    public async Task Several_photos_keep_their_order_through_export_and_import()
    {
        var jane = await Add(source.People, "Jane");
        byte[] a = [.. TestJpeg.Small, 1], b = [.. TestJpeg.Small, 2], c = [.. TestJpeg.Small, 3];
        Assert.Null(await source.People.SetPhotosAsync(jane.Id, [new(null, a), new(null, b), new(null, c)]));
        var saved = await source.People.GetPhotosAsync(jane.Id);
        // c becomes the main photo.
        Assert.Null(await source.People.SetPhotosAsync(jane.Id, [new(saved[2].Id, null), new(saved[0].Id, null), new(saved[1].Id, null)]));

        var exported = await source.Dumps.ExportAsync();
        using (var json = JsonDocument.Parse(exported))
        {
            Assert.Equal(3, json.RootElement.GetProperty("people")[0].GetProperty("photos").GetArrayLength());
        }

        await target.Dumps.ImportAsync((await Read(exported))!);

        var imported = Assert.Single(await target.People.GetAllAsync());
        var photos = await target.People.GetPhotosAsync(imported.Id);
        Assert.Equal([c, a, b], await Task.WhenAll(photos.Select(async p => (await target.People.GetPhotoAsync(p.Id))!.Data)));
    }

    [Fact]
    public async Task Photos_of_a_marriage_keep_their_order_through_export_and_import()
    {
        var john = await Add(source.People, "John");
        var mary = await Add(source.People, "Mary");
        var jane = await Add(source.People, "Jane");
        Assert.Null(await source.People.SetSpousesAsync(john.Id, [jane.Id, mary.Id]));
        var toMary = (await source.People.GetSpousesAsync(john.Id)).Single(s => s.Person.Id == mary.Id).Marriage;
        byte[] a = [.. TestJpeg.Small, 1], b = [.. TestJpeg.Small, 2];
        Assert.Null(await source.People.SetMarriagePhotosAsync(toMary.Id, [new(null, a), new(null, b)]));

        await target.Dumps.ImportAsync((await Read(await source.Dumps.ExportAsync()))!);

        var importedMary = (await target.People.GetAllAsync()).Single(p => p.FirstName == "Mary");
        var marriage = Assert.Single(await target.People.GetSpousesAsync(importedMary.Id)).Marriage;
        var photos = await target.People.GetMarriagePhotosAsync(marriage.Id);
        Assert.Equal([a, b], await Task.WhenAll(photos.Select(async p => (await target.People.GetMarriagePhotoAsync(p.Id))!.Data)));
        Assert.Equal([marriage.Id], (await target.People.GetPhotosOfAllMarriagesAsync()).Keys);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"updatedAt":"2026-12-20T10:30:00Z","data":"AAAA"}""")]
    public async Task Refuses_broken_photos_of_a_marriage(string photo) =>
        Assert.Equal("The file contains invalid data and was not imported.", await ReadError(
            $$"""{"format":"ahnenbaum","version":8,"people":[{"firstNames":["John"],"marriages":[{"spouse":1,"photos":[{{photo}}]}]},{"key":1,"firstNames":["Mary"]}]}"""));

    [Fact]
    public async Task Reads_the_single_photo_of_version_5()
    {
        var dump = await Read(Encoding.UTF8.GetBytes(
            $$$"""{"format":"ahnenbaum","version":5,"people":[{"firstNames":["Jane"],"photo":{"updatedAt":"2026-12-20T10:30:00Z","data":"{{{Convert.ToBase64String(TestJpeg.Small)}}}"}}]}"""));

        var photo = Assert.Single(dump!.Photos);
        Assert.Equal(1, photo.PersonId);
        Assert.Equal(TestJpeg.Small, photo.Data);
    }

    [Fact]
    public async Task Imports_several_photos_with_the_same_time_or_none_in_their_order()
    {
        byte[] a = [.. TestJpeg.Small, 1], b = [.. TestJpeg.Small, 2];
        static string Photo(byte[] jpeg, string time = "") => $$"""{{{time}}"data":"{{Convert.ToBase64String(jpeg)}}"}""";
        const string Time = "\"updatedAt\":\"2026-12-20T10:30:00Z\",";
        var file = $$"""
            {"format":"ahnenbaum","version":8,"people":[
              {"firstNames":["John"],"photos":[{{Photo(b)}},{{Photo(a)}},{{Photo(b)}}],"marriages":[{"spouse":1,"photos":[{{Photo(b)}},{{Photo(a)}}]}]},
              {"key":1,"firstNames":["Mary"],"photos":[{{Photo(b, Time)}},{{Photo(a, Time)}}]}]}
            """;

        await target.Dumps.ImportAsync((await Read(Encoding.UTF8.GetBytes(file)))!);

        var people = await target.People.GetAllAsync();
        var (john, mary) = (people.Single(p => p.FirstName == "John").Id, people.Single(p => p.FirstName == "Mary").Id);
        Assert.Equal([b, a, b], await PhotosOf(john));
        Assert.Equal([b, a], await PhotosOf(mary));
        var marriage = Assert.Single(await target.People.GetSpousesAsync(john)).Marriage;
        Assert.Equal([b, a], await Task.WhenAll((await target.People.GetMarriagePhotosAsync(marriage.Id)).Select(async p => (await target.People.GetMarriagePhotoAsync(p.Id))!.Data)));

        async Task<byte[][]> PhotosOf(int id) =>
            await Task.WhenAll((await target.People.GetPhotosAsync(id)).Select(async p => (await target.People.GetPhotoAsync(p.Id))!.Data));
    }

    [Fact]
    public async Task Several_first_names_survive_export_and_import()
    {
        var person = new Person { FirstNames = ["Johann", " Georg ", "", "Anna Lena"], MainFirstName = "Georg" };
        Assert.Null(await source.People.SaveAsync(person));

        await target.Dumps.ImportAsync((await Read(await source.Dumps.ExportAsync()))!);

        var imported = Assert.Single(await target.People.GetAllAsync());
        Assert.Equal(["Johann", "Georg", "Anna Lena"], imported.FirstNames);
        Assert.Equal("Johann Georg Anna Lena", imported.FullName);
        Assert.Equal(("Georg", "Georg"), (imported.MainFirstName, imported.ShortName));

        // Another order is a change too.
        imported.FirstNames = ["Georg", "Johann"];
        Assert.Null(await target.People.SaveAsync(imported));
        var reordered = (await target.People.FindAsync(imported.Id))!;
        Assert.Equal(["Georg", "Johann"], reordered.FirstNames);
        // The first one is the main one anyway.
        Assert.Null(reordered.MainFirstName);
        Assert.Equal("Georg", reordered.CallName);
    }

    [Fact]
    public async Task Levels_of_certainty_survive_export_and_import()
    {
        Assert.Null(await source.People.SaveAsync(new Person
        {
            FirstNames = ["Johann", " ", "Georg"], FirstNameCertainties = [Certainty.Sure, Certainty.Doubts, Certainty.SpellingDoubts],
            BirthDate = "1850",
            // There is no date of death that could be doubted.
            Certainty = new() { BirthDate = Certainty.Doubts, DeathDate = Certainty.Doubts },
        }));
        Assert.Null(await source.People.SaveAsync(new Person { FirstNames = ["Mary"], FirstNameCertainties = [Certainty.Sure] }));

        var file = await source.Dumps.ExportAsync();
        await target.Dumps.ImportAsync((await Read(file))!);

        var people = (await target.People.GetAllAsync()).OrderBy(p => p.Id).ToList();
        Assert.Equal([Certainty.Sure, Certainty.SpellingDoubts], people[0].FirstNameCertainties);
        Assert.Equal(new FieldCertainties { BirthDate = Certainty.Doubts }, people[0].Certainty);
        Assert.Empty(people[1].FirstNameCertainties);
        Assert.Equal(new FieldCertainties(), people[1].Certainty);
        // Only written for who has doubts.
        Assert.Single(Encoding.UTF8.GetString(file).Split('\n'), l => l.Contains("\"certainty\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(""" "firstNameCertainties":["Doubts","Sure"] """)]
    [InlineData(""" "firstNameCertainties":[7] """)]
    [InlineData(""" "certainty":{"sex":7} """)]
    public async Task Refuses_broken_levels_of_certainty(string levels) =>
        Assert.Equal("The file contains invalid data and was not imported.",
            await ReadError($$"""{"format":"ahnenbaum","version":7,"people":[{"firstNames":["Jane"],{{levels}}}]}"""));

    [Fact]
    public async Task Splits_the_first_names_of_version_2()
    {
        var dump = await Read("""{"format":"ahnenbaum","version":2,"people":[{"firstName":"Johann  Georg"}]}"""u8.ToArray());

        Assert.Equal(["Johann", "Georg"], Assert.Single(dump!.People).FirstNames);
    }

    [Fact]
    public async Task An_import_never_overwrites_a_photo_of_the_copy_saved_before()
    {
        // Written by hand, without the times that usually tell the photos apart.
        byte[] first = [.. TestJpeg.Small, 1], second = [.. TestJpeg.Small, 2];
        await target.Dumps.ImportAsync((await Read(WithPhoto(first)))!);

        var copy = await target.Dumps.ImportAsync((await Read(WithPhoto(second)))!);

        var before = Assert.Single(PhotoFiles.NamesUsedBy(Path.Combine(directory, copy!)));
        Assert.Equal(first, await PhotoFiles.ReadAsync(Path.Combine(directory, PhotoFiles.FolderName), before));
        Assert.Equal(second, (await target.People.GetMainPhotoAsync(Assert.Single(await target.People.GetAllAsync()).Id))?.Data);

        static byte[] WithPhoto(byte[] jpeg) => Encoding.UTF8.GetBytes(
            $$$"""{"format":"ahnenbaum","version":8,"people":[{"firstNames":["Jane"],"photos":[{"data":"{{{Convert.ToBase64String(jpeg)}}}"}]}]}""");
    }

    [Fact]
    public async Task Import_backs_up_the_database_first()
    {
        await Add(target.People, "Someone else");
        var dump = await Read(await source.Dumps.ExportAsync());

        var backup = await target.Dumps.ImportAsync(dump!);

        Assert.NotNull(backup);
        Assert.StartsWith("target.before-Import-", backup);
        Assert.True(File.Exists(Path.Combine(directory, backup)));
        Assert.Empty(await target.People.GetAllAsync());
    }

    [Fact]
    public async Task Export_nests_ancestors_and_refers_to_people_written_before()
    {
        var father = await Add(source.People, "John", sex: Sex.Male);
        var mother = await Add(source.People, "Mary", "Smith", Sex.Female);
        await Add(source.People, "Jane", sex: Sex.Female, father: father.Id, mother: mother.Id);
        await Add(source.People, "Jim", sex: Sex.Male, father: father.Id, mother: mother.Id);
        Assert.Null(await source.People.SetSpousesAsync(father.Id, [mother.Id]));

        using var json = JsonDocument.Parse(await source.Dumps.ExportAsync());

        var root = json.RootElement;
        Assert.Equal(9, root.GetProperty("version").GetInt32());
        Assert.DoesNotContain("\"id\"", root.GetRawText());
        var people = root.GetProperty("people").EnumerateArray().ToList();
        Assert.Equal(["Jane", "Jim"], people.Select(p => p.GetProperty("firstNames")[0].GetString()));
        var janesFather = people[0].GetProperty("father");
        var janesMother = people[0].GetProperty("mother");
        Assert.Equal("John", janesFather.GetProperty("firstNames")[0].GetString());
        Assert.Equal("Doe", janesFather.GetProperty("lastName").GetString());
        Assert.Equal("Smith", janesMother.GetProperty("lastName").GetString());
        // Keys only for people pointed to, in the order of the file; not for Jane and Jim.
        Assert.Equal(1, janesFather.GetProperty("key").GetInt32());
        Assert.Equal(2, janesMother.GetProperty("key").GetInt32());
        Assert.False(people[0].TryGetProperty("key", out _));
        Assert.Equal(2, janesFather.GetProperty("marriages")[0].GetProperty("spouse").GetInt32());
        // Jim's parents were written in full under Jane already.
        Assert.Equal(1, people[1].GetProperty("father").GetProperty("ref").GetInt32());
        Assert.False(people[1].GetProperty("father").TryGetProperty("firstNames", out _));
        Assert.Equal(2, people[1].GetProperty("mother").GetProperty("ref").GetInt32());
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("""{"format":"something else","version":2}""")]
    [InlineData("""[1, 2, 3]""")]
    public async Task Refuses_files_that_are_no_dump(string json) =>
        Assert.Equal("This file is not an Ahnenbaum JSON dump.", await ReadError(json));

    [Fact]
    public async Task Refuses_dumps_of_newer_versions() =>
        Assert.Equal("This file was made by a newer version of Ahnenbaum.",
            await ReadError("""{"format":"ahnenbaum","version":99}"""));

    [Fact]
    public async Task Refuses_the_old_flat_format() =>
        Assert.Equal("This file has an older format that can no longer be imported.",
            await ReadError("""{"format":"ahnenbaum","version":1,"people":[{"id":1,"firstName":"Jane","fatherId":null}]}"""));

    [Theory]
    // A pointer to a key that is not in the file.
    [InlineData("""{"firstName":"Jane","sex":"Female","father":{"ref":7}}""")]
    // No first name.
    [InlineData("""{"firstName":" ","sex":"Female"}""")]
    [InlineData("""{"firstNames":[],"sex":"Female"}""")]
    [InlineData("""{"firstNames":["Jane"," "],"sex":"Female"}""")]
    [InlineData("""{"firstNames":["Jane"],"mainFirstName":"Ann","sex":"Female"}""")]
    // The same key twice.
    [InlineData("""{"key":1,"firstName":"Jane","sex":"Female"},{"key":1,"firstName":"John","sex":"Male"}""")]
    // A pointer at the top.
    [InlineData("""{"key":1,"firstName":"Jane","sex":"Female"},{"ref":1}""")]
    // A pointer with more than the key.
    [InlineData("""{"firstName":"Jane","sex":"Female","father":{"ref":2,"firstName":"John"}},{"key":2,"firstName":"John","sex":"Male"}""")]
    // Two people who are each other's father.
    [InlineData("""{"key":1,"firstName":"Jane","sex":"Male","father":{"firstName":"John","sex":"Male","father":{"ref":1}}}""")]
    // A marriage with someone who is not in the file.
    [InlineData("""{"firstName":"Jane","sex":"Female","marriages":[{"spouse":5}]}""")]
    // The same couple twice, once from each side.
    [InlineData("""{"key":1,"firstName":"Jane","marriages":[{"spouse":2}]},{"key":2,"firstName":"John","marriages":[{"spouse":1}]}""")]
    public async Task Refuses_invalid_people(string people) =>
        Assert.Equal("The file contains invalid data and was not imported.",
            await ReadError($$"""{"format":"ahnenbaum","version":2,"people":[{{people}}]}"""));

    [Fact]
    public async Task An_invalid_dump_never_replaces_the_data()
    {
        await Add(target.People, "Jane");

        // Nobody is in it who could be the member.
        await Assert.ThrowsAsync<ArgumentException>(() => target.Dumps.ImportAsync(new JsonDump { Groups = [new(1, "Family")], GroupMembers = [new(1, 7)] }));

        Assert.Equal("Jane", Assert.Single(await target.People.GetAllAsync()).FirstName);
        Assert.Empty(Directory.GetFiles(directory, "*.before-Import-*"));
    }

    [Theory]
    [InlineData("birthDate", Person.MaxDateLength)]
    [InlineData("deathDate", Person.MaxDateLength)]
    [InlineData("birthPlace", Person.MaxPlaceLength)]
    [InlineData("deathPlace", Person.MaxPlaceLength)]
    [InlineData("notes", Person.MaxNotesLength)]
    public async Task Refuses_too_long_texts(string field, int max)
    {
        string Dump(int length) => $$"""{"format":"ahnenbaum","version":2,"people":[{"firstName":"Jane","{{field}}":"{{new string('x', length)}}"}]}""";
        Assert.Single((await Read(Encoding.UTF8.GetBytes(Dump(max))))!.People);
        Assert.Equal("The file contains invalid data and was not imported.", await ReadError(Dump(max + 1)));
    }

    [Fact]
    public async Task Reads_pointers_to_people_written_later()
    {
        var dump = await Read("""
            {"format":"ahnenbaum","version":2,"people":[
              {"firstName":"Jim","father":{"ref":1},"marriages":[{"spouse":2,"date":"1900"}]},
              {"firstName":"Jane","father":{"key":1,"firstName":"John"}},
              {"key":2,"firstName":"Ann"}]}
            """u8.ToArray());

        var byName = dump!.People.ToDictionary(p => p.FirstNames.Single());
        Assert.Equal(byName["John"].Id, byName["Jim"].FatherId);
        Assert.Equal(byName["John"].Id, byName["Jane"].FatherId);
        var marriage = Assert.Single(dump.Marriages);
        Assert.Equal((byName["Jim"].Id, byName["Ann"].Id), (marriage.Person1Id, marriage.Person2Id));
    }

    [Fact]
    public async Task Imported_dates_are_stored_like_typed_ones()
    {
        var dump = await Read("""
            {"format":"ahnenbaum","version":7,"people":[
              {"firstNames":["Jane"],"birthDate":"about 1850","deathDate":"spring 1910","marriages":[{"spouse":1,"date":"12 Mar 1875","divorced":true,"divorceDate":"before 1880"}]},
              {"key":1,"firstNames":["John"]}]}
            """u8.ToArray());
        await target.Dumps.ImportAsync(dump!);

        var jane = (await target.People.GetAllAsync()).Single(p => p.FirstName == "Jane");
        Assert.Equal(("ABT 1850", "spring 1910"), (jane.BirthDate, jane.DeathDate));
        var marriage = Assert.Single(await target.People.GetAllMarriagesAsync());
        Assert.Equal(("12 MAR 1875", "BEF 1880"), (marriage.Date, marriage.DivorceDate));
    }

    [Fact]
    public async Task Imported_dates_of_photos_are_stored_like_typed_ones()
    {
        var photo = $$"""{"date":"about 1850","data":"{{Convert.ToBase64String(TestJpeg.Small)}}"}""";
        var dump = await Read(Encoding.UTF8.GetBytes(
            $$"""{"format":"ahnenbaum","version":9,"people":[{"firstNames":["Jane"],"photos":[{{photo}}],"marriages":[{"spouse":1,"photos":[{{photo}}]}]},{"key":1,"firstNames":["John"]}]}"""));
        await target.Dumps.ImportAsync(dump!);

        var jane = (await target.People.GetAllAsync()).Single(p => p.FirstName == "Jane");
        Assert.Equal("ABT 1850", Assert.Single(await target.People.GetPhotosAsync(jane.Id)).Date);
        var marriage = Assert.Single(await target.People.GetAllMarriagesAsync());
        Assert.Equal("ABT 1850", Assert.Single(await target.People.GetMarriagePhotosAsync(marriage.Id)).Date);
    }

    [Fact]
    public async Task Imported_texts_are_stored_like_typed_ones()
    {
        var dump = await Read("""
            {"format":"ahnenbaum","version":7,"people":[
              {"firstNames":["Jane"],"birthDate":" spring 1850 ","birthPlace":" ","deathPlace":" Springfield ","notes":" ","certainty":{"birthPlace":"Doubts","deathPlace":"Doubts"},
               "marriages":[{"spouse":1,"place":" ","divorced":false,"divorceDate":"in winter"}]},
              {"key":1,"firstNames":["John"]}]}
            """u8.ToArray());
        await target.Dumps.ImportAsync(dump!);

        var jane = (await target.People.GetAllAsync()).Single(p => p.FirstName == "Jane");
        Assert.Equal((null, "Springfield", null), (jane.BirthPlace, jane.DeathPlace, jane.Notes));
        Assert.Equal(new FieldCertainties { DeathPlace = Certainty.Doubts }, jane.Certainty);
        Assert.Equal(["Springfield"], await target.People.GetPlacesAsync());
        var marriage = Assert.Single(await target.People.GetAllMarriagesAsync());
        Assert.Equal((null, null), (marriage.Place, marriage.DivorceDate));
        // Listed once, and the form can be saved with it.
        Assert.Equal("spring 1850", Assert.Single(await target.People.GetUnclearDatesAsync()).Value);
        Assert.Null(await target.People.SaveAsync(jane));
    }

    [Fact]
    public async Task Refuses_photos_that_are_no_jpeg() =>
        Assert.Equal("The file contains invalid data and was not imported.", await ReadError(
            """{"format":"ahnenbaum","version":2,"people":[{"firstName":"Jane","sex":"Female","photo":{"updatedAt":"2026-01-01T00:00:00Z","data":"iVBORw0KGgo="}}]}"""));

    [Fact]
    public async Task Last_names_that_differ_only_in_case_become_one()
    {
        var dump = await Read("""
            {"format":"ahnenbaum","version":2,"people":[
              {"firstName":"Jane","lastName":"Doe","father":{"firstName":"John","lastName":"DOE "}}]}
            """u8.ToArray());

        var name = Assert.Single(dump!.LastNames);
        Assert.Equal("Doe", name.Name);
        Assert.All(dump.People, p => Assert.Equal(name.Id, p.LastNameId));
    }

    [Fact]
    public async Task Changes_nothing_while_another_program_uses_the_database()
    {
        await Add(source.People, "Jane");
        await Add(target.People, "Someone else");
        var dump = await Read(await source.Dumps.ExportAsync());
        var factory = new TestFactory(Path.Combine(directory, "target.abdb"), timeout: 1);
        using var history = new ChangeHistory(factory);
        await history.RecordAsync(ChangeHistory.AddPerson, () => Task.FromResult("Max"), () => Add(target.People, "Max"));

        await using (var other = factory.CreateDbContext())
        {
            await other.Database.OpenConnectionAsync();
            await other.Database.ExecuteSqlRawAsync("BEGIN IMMEDIATE");
            // The page shows a message for errors of the database.
            await Assert.ThrowsAnyAsync<DbException>(() => history.ReplaceAllAsync(async () =>
            {
                await new JsonDumpService(factory).ImportAsync(dump!);
                return true;
            }));
        }

        Assert.Equal(["Max", "Someone else"], (await target.People.GetAllAsync()).Select(p => p.FirstName).Order());
        Assert.Equal("Max", history.NextUndo?.Name);
    }
}
