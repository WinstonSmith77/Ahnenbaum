using System.Text;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class JsonDumpTests : IDisposable
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ahnenbaum-dump-{Guid.NewGuid()}");
    private readonly (PersonService People, JsonDumpService Dumps) source;
    private readonly (PersonService People, JsonDumpService Dumps) target;

    public JsonDumpTests()
    {
        Directory.CreateDirectory(directory);
        source = Open("source.db");
        target = Open("target.db");
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private (PersonService, JsonDumpService) Open(string file)
    {
        var options = new DbContextOptionsBuilder<FamilyTreeDbContext>()
            .UseSqlite($"Data Source={Path.Combine(directory, file)};Pooling=False").Options;
        var factory = new Factory(options);
        using (var db = factory.CreateDbContext()) DatabaseMigrator.Migrate(db);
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
        Assert.Null(await source.People.SetPhotoAsync(child.Id, Jpeg));

        var dump = await Read(await source.Dumps.ExportAsync());
        await Add(target.People, "Someone else", "Other");
        await target.Dumps.ImportAsync(dump!);

        var people = await target.People.GetAllAsync();
        Assert.Equal(["Jane", "John", "Mary"], people.Select(p => p.FirstName).Order());
        var jane = people.Single(p => p.FirstName == "Jane");
        Assert.Equal(child.Id, jane.Id);
        Assert.Equal((father.Id, mother.Id), (jane.FatherId, jane.MotherId));
        Assert.Equal("Jane Doe", jane.FullName);
        Assert.Equal("Miller", jane.BirthName?.Name);
        Assert.Equal(("ABT 1850", "Springfield", "Made-up person"), (jane.BirthDate, jane.BirthPlace, jane.Notes));
        Assert.Equal(Sex.Female, people.Single(p => p.FirstName == "Mary").Sex);
        Assert.Equal(["Doe", "Miller", "Smith"], (await target.People.GetLastNamesAsync()).Select(n => n.Name).Order());
        Assert.Equal(mother.Id, Assert.Single(await target.People.GetSpousesAsync(father.Id)).Person.Id);
        Assert.Equal(Jpeg, (await target.People.GetPhotoAsync(child.Id))?.Data);
        var photo = Assert.Single(dump!.Photos);
        Assert.Equal(DateTimeKind.Utc, photo.UpdatedAt.Kind);
        Assert.Equal(photo.UpdatedAt, Assert.Single((await target.Dumps.CreateAsync()).Photos).UpdatedAt);

        // New people get new ids after the imported ones.
        var added = await Add(target.People, "New");
        Assert.True(added.Id > people.Max(p => p.Id));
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

    [Theory]
    [InlineData("not json at all")]
    [InlineData("""{"format":"something else","version":1}""")]
    [InlineData("""[1, 2, 3]""")]
    public async Task Refuses_files_that_are_no_dump(string json) =>
        Assert.Equal("This file is not an Ahnenbaum JSON dump.", await ReadError(json));

    [Fact]
    public async Task Refuses_dumps_of_newer_versions() =>
        Assert.Equal("This file was made by a newer version of Ahnenbaum.",
            await ReadError("""{"format":"ahnenbaum","version":99}"""));

    [Theory]
    // A father who is not in the file.
    [InlineData("""{"id":1,"firstName":"Jane","sex":"Female","fatherId":7}""")]
    // A last name that is not in the file.
    [InlineData("""{"id":1,"firstName":"Jane","sex":"Female","lastNameId":7}""")]
    // No first name.
    [InlineData("""{"id":1,"firstName":" ","sex":"Female"}""")]
    // The same id twice.
    [InlineData("""{"id":1,"firstName":"Jane","sex":"Female"},{"id":1,"firstName":"John","sex":"Male"}""")]
    // Two people who are each other's father.
    [InlineData("""{"id":1,"firstName":"Jane","sex":"Male","fatherId":2},{"id":2,"firstName":"John","sex":"Male","fatherId":1}""")]
    public async Task Refuses_invalid_people(string people) =>
        Assert.Equal("The file contains invalid data and was not imported.",
            await ReadError($$"""{"format":"ahnenbaum","version":1,"people":[{{people}}]}"""));

    [Fact]
    public async Task Refuses_photos_that_are_no_jpeg() =>
        Assert.Equal("The file contains invalid data and was not imported.", await ReadError(
            """{"format":"ahnenbaum","version":1,"people":[{"id":1,"firstName":"Jane","sex":"Female"}],"photos":[{"personId":1,"updatedAt":"2026-01-01T00:00:00Z","data":"iVBORw0KGgo="}]}"""));

    [Fact]
    public async Task Refuses_last_names_that_differ_only_in_case() =>
        Assert.Equal("The file contains invalid data and was not imported.", await ReadError(
            """{"format":"ahnenbaum","version":1,"lastNames":[{"id":1,"name":"Doe"},{"id":2,"name":"DOE"}]}"""));

    [Fact]
    public async Task Refused_files_leave_the_data_alone()
    {
        await Add(target.People, "Someone else");
        Assert.NotNull(await ReadError("""{"format":"ahnenbaum","version":1,"people":[{"id":1,"firstName":"Jane","fatherId":9}]}"""));
        Assert.Single(await target.People.GetAllAsync());
    }

    private sealed class Factory(DbContextOptions<FamilyTreeDbContext> options) : IDbContextFactory<FamilyTreeDbContext>
    {
        public FamilyTreeDbContext CreateDbContext() => new(options);
    }
}
