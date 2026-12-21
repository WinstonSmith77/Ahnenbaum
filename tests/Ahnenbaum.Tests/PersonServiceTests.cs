using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class PersonServiceTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"ahnenbaum-test-{Guid.NewGuid()}.db");
    private readonly PersonService service;

    public PersonServiceTests()
    {
        var options = new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
        var factory = new Factory(options);
        using (var db = factory.CreateDbContext()) DatabaseMigrator.Migrate(db);
        service = new PersonService(factory);
    }

    public void Dispose() => File.Delete(path);

    private async Task<Person> Add(string firstName, int? father = null, int? mother = null)
    {
        var p = new Person { FirstName = firstName, LastName = "Doe", FatherId = father, MotherId = mother };
        Assert.Null(await service.SaveAsync(p));
        return p;
    }

    [Fact]
    public async Task Saves_and_returns_ancestors()
    {
        var grandpa = await Add("Otto");
        var father = await Add("John", grandpa.Id);
        var child = await Add("Jane", father.Id);

        var ancestors = await service.GetAncestorsAsync(child.Id);

        Assert.Equal(new[] { "Jane", "John", "Otto" }, ancestors.Select(a => a.Person.FirstName));
        Assert.Equal(new long[] { 1, 2, 4 }, ancestors.Select(a => a.Number));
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

    private sealed class Factory(DbContextOptions<FamilyTreeDbContext> options) : IDbContextFactory<FamilyTreeDbContext>
    {
        public FamilyTreeDbContext CreateDbContext() => new(options);
    }
}
