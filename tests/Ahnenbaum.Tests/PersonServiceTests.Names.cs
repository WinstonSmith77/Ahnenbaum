using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public sealed partial class PersonServiceTests
{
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
    public async Task A_person_with_the_same_last_and_birth_name_counts_once()
    {
        var (doe, roe) = (await service.GetOrAddLastNameAsync("Doe"), await service.GetOrAddLastNameAsync("Roe"));
        Assert.Null(await service.SaveAsync(new Person { FirstName = "John", LastNameId = doe }));
        Assert.Null(await service.SaveAsync(new Person { FirstName = "Mary", LastNameId = roe, BirthNameId = roe }));

        Assert.Equal(["Doe", "Roe"], (await service.GetLastNamesAsync()).Select(n => n.Name));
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
    public async Task Takes_only_names_that_an_import_accepts()
    {
        Assert.Equal(await service.GetOrAddLastNameAsync("Müller"), await service.GetOrAddLastNameAsync("MÜLLER"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetOrAddLastNameAsync(new string('x', LastName.MaxNameLength + 1)));
        Assert.Equal("The first names are too long (at most 200 characters).",
            await service.SaveAsync(new Person { FirstNames = [new string('x', 150), new string('y', 150)] }));
    }
}
