using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class KinshipTests
{
    private const Sex M = Sex.Male, F = Sex.Female;

    private static Person P(int id, Sex sex, int? father = null, int? mother = null) =>
        new() { Id = id, FirstName = $"Person{id}", Sex = sex, FatherId = father, MotherId = mother };

    private static Marriage Couple(int a, int b, bool divorced = false) => new() { Id = (100 * a) + b, Person1Id = a, Person2Id = b, Divorced = divorced };

    // 1 is selected: parents 2 + 3, grandparents 4 + 5, sister 6, wife 7 and ex-wife 8.
    private static readonly Person[] People =
    [
        P(1, M, 2, 3), P(2, M, 4, 5), P(3, F), P(4, M), P(5, F), P(6, F, 2, 3), P(7, F, 20, 21), P(8, F),
        P(9, M, 1, 7), P(10, F, 9), P(11, F), // Son, granddaughter, the son's wife.
        P(12, M), P(13, M, 12, 6), P(14, F, 13), // The sister's husband, nephew, grandniece.
        P(15, M, 4, 5), P(16, F), P(17, F, 15, 16), P(18, M, null, 17), // Uncle, his wife, cousin, her son.
        P(19, F, 2, 8), // Half-sister, whose mother is the ex-wife.
        P(20, M), P(21, F), P(22, F, 20, 21), P(23, M, null, 22), P(24, M), // The wife's parents, sister, her son and husband.
        P(25, M, null, 7), // The wife's son from before.
        P(26, Sex.Unknown, 1, 27), P(27, F), // A child with someone 1 is not married to.
        P(28, M), // The mother's second husband.
        P(29, M), // Not connected.
    ];

    private static readonly Marriage[] Marriages =
    [
        Couple(2, 3), Couple(4, 5), Couple(1, 7), Couple(1, 8, divorced: true), Couple(9, 11), Couple(6, 12),
        Couple(15, 16), Couple(20, 21), Couple(22, 24), Couple(3, 28),
    ];

    private static string Describe(Relation r) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, r.Key,
            [.. new object?[] { r.Inner is null ? null : Describe(r.Inner), r.Number }.Where(v => v is not null)]);

    [Theory]
    [InlineData(2, "Father", 1)]
    [InlineData(3, "Mother", 1)]
    [InlineData(4, "Father's father", 2)]
    [InlineData(5, "Father's mother", 2)]
    [InlineData(6, "Sister", 2)]
    [InlineData(7, "Wife", null)]
    [InlineData(8, "Ex-wife", null)]
    [InlineData(9, "Son", 1)]
    [InlineData(10, "Granddaughter", 2)]
    [InlineData(11, "Daughter-in-law", 1)]
    [InlineData(12, "Brother-in-law", 2)]
    [InlineData(13, "Nephew", 3)]
    [InlineData(14, "Grandniece", 4)]
    [InlineData(15, "Uncle", 3)]
    [InlineData(16, "Aunt (by marriage)", 3)]
    [InlineData(17, "Cousin (female)", 4)]
    [InlineData(18, "Cousin (male), 1× removed", 5)]
    [InlineData(19, "Half-sister", 2)]
    [InlineData(20, "Father-in-law", 1)]
    [InlineData(22, "Sister-in-law", 2)]
    [InlineData(23, "Nephew (by marriage)", 3)]
    [InlineData(24, "Distant in-law", null)]
    [InlineData(25, "Stepson", 1)]
    [InlineData(26, "Child", 1)]
    [InlineData(27, "Partner", null)]
    [InlineData(28, "Stepfather", 1)]
    public void Names_the_relationship_and_its_degree(int id, string expected, int? degree)
    {
        var relation = Kinship.Of(People, Marriages, 1)[id];

        Assert.Equal(expected, Describe(relation));
        Assert.Equal(degree, relation.Degree);
    }

    // 1 is selected: father 2 and mother 3, whose parents are 4 to 7; 8 is the second wife of 6; 9 is the wife, 10 her mother, 11 the mother of that one.
    [Theory]
    [InlineData(4, "Father's father")]
    [InlineData(5, "Father's mother")]
    [InlineData(6, "Mother's father")]
    [InlineData(7, "Mother's mother")]
    [InlineData(8, "Grandmother (by marriage)")]
    [InlineData(11, "Mother's mother (by marriage)")]
    [InlineData(12, "Great-grandmother")]
    public void Tells_the_grandparents_of_both_sides_apart(int id, string expected)
    {
        Person[] people = [P(1, M, 2, 3), P(2, M, 4, 5), P(3, F, 6, 7), P(4, M), P(5, F), P(6, M), P(7, F, null, 12), P(8, F), P(9, F, null, 10), P(10, F, null, 11), P(11, F), P(12, F)];

        Assert.Equal(expected, Describe(Kinship.Of(people, [Couple(6, 8), Couple(1, 9)], 1)[id]));
    }

    [Fact]
    public void Leaves_out_the_person_and_those_without_a_connection()
    {
        var relations = Kinship.Of(People, Marriages, 1);

        Assert.Equal(People.Select(p => p.Id).Except([1, 29]).Order(), relations.Keys.Order());
        Assert.Empty(Kinship.Of(People, Marriages, 99));
    }

    [Theory]
    [InlineData(5, 0, "3× great-grandfather")]
    [InlineData(0, 4, "2× great-grandson")]
    [InlineData(3, 1, "Great-uncle")]
    [InlineData(4, 1, "1× great-grand-uncle")]
    [InlineData(1, 4, "1× great-grandnephew")]
    [InlineData(3, 3, "Cousin of degree 2 (male)")]
    [InlineData(3, 2, "Parent's cousin (male)")]
    [InlineData(2, 3, "Cousin (male), 1× removed")]
    [InlineData(4, 2, "Cousin (male), 2× removed")]
    public void Counts_distant_relatives(int up, int down, string expected) =>
        Assert.Equal(expected, Describe(Kinship.Blood(up, down, Sex.Male)));

    [Fact]
    public void A_sibling_with_an_unknown_parent_is_not_called_half() =>
        Assert.Equal("Sister", Kinship.Of([P(1, M, 2, 3), P(2, M), P(3, F), P(4, F, 2)], [], 1)[4].Key);

    [Fact]
    public void Survives_people_who_are_their_own_ancestors() =>
        Assert.Equal(2, Kinship.Of([P(1, M, 2), P(2, M, 1), P(3, F, 1)], [], 1).Count);
}
