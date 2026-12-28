using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class PedigreeTests
{
    private static Person P(int id, int? father = null, int? mother = null) =>
        new() { Id = id, FirstName = $"Person{id}", FatherId = father, MotherId = mother };

    [Fact]
    public void Numbers_ancestors_by_Ahnentafel()
    {
        var people = new[] { P(1, 2, 3), P(2, 4, 5), P(3), P(4), P(5, null, 6), P(6) }.ToDictionary(p => p.Id);

        var ancestors = Pedigree.Build(people, 1);

        Assert.Equal([1, 2, 3, 4, 5, 11], ancestors.Select(a => a.Number));
        Assert.Equal([1, 2, 3, 4, 5, 6], ancestors.Select(a => a.Person.Id));
        Assert.Equal(3, ancestors.Single(a => a.Number == 11).Generation);
    }

    [Fact]
    public void Pedigree_collapse_lists_person_under_several_numbers()
    {
        // Parents 2 and 3 are siblings with the same parents 4 and 5.
        var people = new[] { P(1, 2, 3), P(2, 4, 5), P(3, 4, 5), P(4), P(5) }.ToDictionary(p => p.Id);

        var ancestors = Pedigree.Build(people, 1);

        Assert.Equal([1, 2, 3, 4, 5, 6, 7], ancestors.Select(a => a.Number));
        Assert.Equal(2, ancestors.Count(a => a.Person.Id == 4));
    }

    [Fact]
    public void Cycle_in_broken_data_stops()
    {
        var people = new[] { P(1, 2), P(2, 1) }.ToDictionary(p => p.Id);

        var ancestors = Pedigree.Build(people, 1);

        Assert.Equal([1, 2], ancestors.Select(a => a.Number));
    }

    [Fact]
    public void Unknown_person_gives_empty_list() =>
        Assert.Empty(Pedigree.Build(new Dictionary<int, Person>(), 42));

    [Fact]
    public void Finds_all_descendants()
    {
        var people = new[] { P(1), P(2, 1), P(3, null, 2), P(4, 3), P(5) };

        Assert.Equal([2, 3, 4], Pedigree.Descendants(people, 1).Order());
    }

    [Theory]
    [InlineData(1, "Subject")]
    [InlineData(2, "Father")]
    [InlineData(3, "Mother")]
    [InlineData(4, "Father's father")]
    [InlineData(5, "Father's mother")]
    [InlineData(6, "Mother's father")]
    [InlineData(7, "Mother's mother")]
    [InlineData(8, "Great-grandfather")]
    [InlineData(17, "Great-great-grandmother")]
    [InlineData(32, "3× great-grandfather")]
    public void Describes_relationship(long number, string expected) =>
        Assert.Equal(expected, Pedigree.Relationship(number));
}
