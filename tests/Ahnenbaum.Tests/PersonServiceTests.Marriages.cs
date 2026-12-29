using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Tests;

public sealed partial class PersonServiceTests
{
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

        Assert.Equal("A person cannot marry themselves.", await service.SaveMarriageAsync(new Marriage { Person1Id = john.Id, Person2Id = john.Id }));
        Assert.Equal("These two people are already recorded as spouses.", await service.SaveMarriageAsync(new Marriage { Person1Id = mary.Id, Person2Id = john.Id }));
        Assert.Equal("Please choose both spouses.", await service.SaveMarriageAsync(new Marriage { Person1Id = john.Id, Person2Id = 999 }));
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
        Assert.Equal("A person cannot marry themselves.", await service.SetSpousesAsync(john.Id, [john.Id]));
        Assert.Equal("Please choose both spouses.", await service.SetSpousesAsync(john.Id, [999]));
        Assert.Equal(2, (await service.GetSpousesAsync(john.Id)).Count);
    }
}
