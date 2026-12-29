using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

/// <summary>In parts like <see cref="PersonService"/> itself.</summary>
public sealed partial class PersonServiceTests : IDisposable
{
    // In a folder of its own, as the photo files go next to the database.
    private readonly string path = Path.Combine(Directory.CreateTempSubdirectory("ahnenbaum-test-").FullName, "test.abdb");
    private readonly TestFactory factory;
    private readonly PersonService service;

    public PersonServiceTests()
    {
        factory = TestFactory.Migrated(path);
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
        await ChangesAsync(() => service.SetPhotosAsync(john.Id, [new(null, TestJpeg.Small)]));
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
        await ChangesAsync(() => service.SetMarriagePhotosAsync(marriage.Id, [new(null, TestJpeg.Small)]));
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

        Assert.Equal("A person cannot be a parent of themselves or of their descendants.", error);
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
    public async Task Refuses_parents_who_are_the_same_or_gone()
    {
        var kim = await Add("Kim");

        Assert.Equal("Father and mother cannot be the same person.", await service.SaveAsync(new Person { FirstName = "Max", FatherId = kim.Id, MotherId = kim.Id }));
        Assert.Equal("A selected parent no longer exists.", await service.SaveAsync(new Person { FirstName = "Max", FatherId = 999 }));
        Assert.Equal("A selected parent no longer exists.", await service.SaveAsync(new Person { FirstName = "Max", MotherId = 999 }));
        Assert.Equal(1, await service.CountAsync());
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

        Assert.Null(await service.SetChildrenAsync(parent.Id, Sex.Female, []));
        Assert.Null((await service.FindAsync(anna.Id))!.MotherId);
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
    public async Task Rejects_invalid_children()
    {
        var grandpa = await Add("Otto");
        var father = await Add("John", grandpa.Id);
        var other = await Add("Paul");
        var child = await Add("Jane", other.Id);

        Assert.Equal("Please set the sex to male or female before adding children.", await service.SetChildrenAsync(father.Id, Sex.Unknown, [child.Id]));
        Assert.Equal("A person cannot be a child of themselves or of their descendants.", await service.SetChildrenAsync(father.Id, Sex.Male, [grandpa.Id]));
        Assert.Equal("A selected child already has a father.", await service.SetChildrenAsync(father.Id, Sex.Male, [child.Id]));
        Assert.Equal("A selected child no longer exists.", await service.SetChildrenAsync(father.Id, Sex.Male, [999]));
        Assert.DoesNotContain(PersonService.PossibleChildren(await service.GetAllAsync(), father.Id), p => p.Id == grandpa.Id || p.Id == father.Id);
        Assert.Equal(other.Id, (await service.FindAsync(child.Id))!.FatherId);
    }

    [Fact]
    public async Task Stores_dates_in_one_format_and_refuses_unclear_ones()
    {
        var john = new Person { FirstName = "John", BirthDate = "12. März 1850", DeathDate = "um 1910" };
        Assert.Null(await service.SaveAsync(john));
        var stored = (await service.FindAsync(john.Id))!;
        Assert.Equal(("12 MAR 1850", "ABT 1910"), (stored.BirthDate, stored.DeathDate));

        stored.BirthDate = "spring 1850";
        Assert.StartsWith("Please check the date of birth.", await service.SaveAsync(stored), StringComparison.Ordinal);
        (stored.BirthDate, stored.DeathDate) = (null, "31 Feb 1910");
        Assert.StartsWith("Please check the date of death.", await service.SaveAsync(stored), StringComparison.Ordinal);

        var mary = await Add("Mary");
        var marriage = new Marriage { Person1Id = john.Id, Person2Id = mary.Id, Date = "03/12/1875" };
        Assert.StartsWith("Please check the date of marriage.", await service.SaveMarriageAsync(marriage), StringComparison.Ordinal);
        (marriage.Date, marriage.Divorced, marriage.DivorceDate) = ("1875", true, "later");
        Assert.StartsWith("Please check the date of divorce.", await service.SaveMarriageAsync(marriage), StringComparison.Ordinal);
        // Without a divorce its date is dropped.
        marriage.Divorced = false;
        marriage.Date = "between 1870 and 1875";
        Assert.Null(await service.SaveMarriageAsync(marriage));
        Assert.Equal("BET 1870 AND 1875", (await service.FindMarriageAsync(marriage.Id))!.Date);
    }

    [Fact]
    public async Task Keeps_an_old_unclear_date_until_it_is_changed_and_lists_it()
    {
        var john = await Add("John");
        await using (var db = factory.CreateDbContext())
        {
            await db.People.Where(p => p.Id == john.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.BirthDate, "spring 1850"));
        }

        var stored = (await service.FindAsync(john.Id))!;
        stored.Notes = "Farmer";
        Assert.Null(await service.SaveAsync(stored));

        var mary = await Add("Mary");
        var marriage = new Marriage { Person1Id = john.Id, Person2Id = mary.Id, Divorced = true };
        Assert.Null(await service.SaveMarriageAsync(marriage));
        await using (var db = factory.CreateDbContext())
        {
            await db.People.Where(p => p.Id == mary.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.DeathDate, "in winter"));
            await db.Marriages.ExecuteUpdateAsync(s => s.SetProperty(m => m.Date, "after the war").SetProperty(m => m.DivorceDate, "later"));
        }

        Assert.Equal(
            [
                new("John Doe", "Date of birth", "spring 1850", $"person/{john.Id}/edit"),
                new("Mary Doe", "Date of death", "in winter", $"person/{mary.Id}/edit"),
                new("John Doe & Mary Doe", "Date of marriage", "after the war", $"marriage/{marriage.Id}/edit?personId={john.Id}"),
                new("John Doe & Mary Doe", "Date of divorce", "later", $"marriage/{marriage.Id}/edit?personId={john.Id}"),
            ],
            await service.GetUnclearDatesAsync());
    }

    [Theory]
    [InlineData("31 FEB 1850")] // The forms show it as "31 February 1850".
    [InlineData("BET 1860 AND 1850")]
    [InlineData("spring  of 1850")] // Two spaces, which typed text never has.
    public async Task Keeps_an_old_unclear_date_as_the_forms_show_it(string old)
    {
        var john = await Add("John");
        var mary = await Add("Mary");
        var marriage = new Marriage { Person1Id = john.Id, Person2Id = mary.Id };
        Assert.Null(await service.SaveMarriageAsync(marriage));
        await using (var db = factory.CreateDbContext())
        {
            await db.People.Where(p => p.Id == john.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.BirthDate, old));
            await db.Marriages.ExecuteUpdateAsync(s => s.SetProperty(m => m.Date, old));
        }

        // Neither as it is stored nor as it is shown is it a new value.
        foreach (var shown in new[] { old, GenealogyDate.Format(old) })
        {
            john.BirthDate = marriage.Date = shown;
            Assert.Null(await service.SaveAsync(john));
            Assert.Null(await service.SaveMarriageAsync(marriage));
            Assert.Equal(old, (await service.FindAsync(john.Id))!.BirthDate);
            Assert.Equal(old, (await service.FindMarriageAsync(marriage.Id))!.Date);
        }

        john.BirthDate = "30 Feb 1850";
        Assert.StartsWith("Please check the date of birth.", await service.SaveAsync(john), StringComparison.Ordinal);
    }
}
