using Ahnenbaum.Web.Data;
using Microsoft.Extensions.Localization;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// How someone is related to the selected person. <paramref name="Key"/> is a UI text key, whose placeholders are filled with
/// <paramref name="Inner"/> and then <paramref name="Number"/>, as far as they are given.
/// <paramref name="Degree"/> counts the steps through parents and children; relatives by marriage have the degree of the spouse
/// they are related through. It is null for partners and for people who are only distantly connected.
/// </summary>
public record Relation(string Key, int? Degree = null, int? Number = null, Relation? Inner = null)
{
    public string Text(IStringLocalizer localizer)
    {
        var values = new List<object>();
        if (Inner is not null)
        {
            values.Add(Inner.Text(localizer));
        }

        if (Number is int number)
        {
            values.Add(number);
        }

        return localizer[Key, [.. values]];
    }
}

/// <summary>Names the relationship of everyone in a family to one person.</summary>
public static class Kinship
{
    /// <summary>
    /// The way to a blood relative: so many generations up to the closest common ancestor, and down again.
    /// <paramref name="ViaFather"/> tells whether the first step up is the father or the mother; null without a step up.
    /// </summary>
    private readonly record struct Path(int Up, int Down, bool? ViaFather = null);

    /// <summary>The relationship of all others to the person. People without any connection are missing.</summary>
    public static Dictionary<int, Relation> Of(IReadOnlyCollection<Person> people, IReadOnlyCollection<Marriage> marriages, int rootId)
    {
        var result = new Dictionary<int, Relation>();
        var byId = people.ToDictionary(p => p.Id);
        if (!byId.TryGetValue(rootId, out var root))
        {
            return result;
        }

        var children = people
            .SelectMany(p => Parents(p).Select(parent => (Parent: parent, Child: p.Id)))
            .ToLookup(x => x.Parent, x => x.Child);
        var couples = marriages
            .Where(m => byId.ContainsKey(m.Person1Id) && byId.ContainsKey(m.Person2Id))
            .SelectMany(m => new[] { (From: m.Person1Id, To: m.Person2Id, m.Divorced), (From: m.Person2Id, To: m.Person1Id, m.Divorced) })
            .ToLookup(x => x.From, x => (Id: x.To, x.Divorced));

        // A couple that married again after a divorce is married.
        foreach (var spouse in couples[rootId].GroupBy(c => c.Id))
        {
            result[spouse.Key] = Spouse(byId[spouse.Key].Sex, spouse.All(c => c.Divorced));
        }

        var blood = BloodRelatives(rootId);
        foreach (var (id, path) in blood.Where(b => b.Key != rootId))
        {
            result.TryAdd(id, Blood(path.Up, path.Down, byId[id].Sex, IsHalfSibling(byId[id]), path.ViaFather));
        }

        // By marriage: the spouses of blood relatives, and the blood relatives of the spouse. The closest one counts.
        var byMarriage = new List<(int Id, Relation Relation)>();
        foreach (var (id, path) in blood.Where(b => b.Key != rootId))
        {
            byMarriage.AddRange(couples[id].Select(c => (c.Id, SpouseOfRelative(path.Up, path.Down, byId[c.Id].Sex))));
        }

        foreach (var spouse in couples[rootId].Select(c => c.Id).Distinct())
        {
            byMarriage.AddRange(BloodRelatives(spouse).Where(b => b.Key != spouse)
                .Select(b => (b.Key, RelativeOfSpouse(b.Value.Up, b.Value.Down, byId[b.Key].Sex, b.Value.ViaFather))));
        }

        foreach (var (id, relation) in byMarriage.Where(r => r.Id != rootId).OrderBy(r => r.Relation.Degree))
        {
            result.TryAdd(id, relation);
        }

        // Parents of a common child who are not recorded as married.
        foreach (var id in blood.Keys)
        {
            foreach (var partner in children[id].SelectMany(c => Parents(byId[c])).Where(p => p != id && p != rootId))
            {
                result.TryAdd(partner, id == rootId ? new Relation("Partner") : new Relation("Partner: {0}", Inner: result[id]));
            }
        }

        foreach (var id in FamilyGraph.Connected(people, marriages, rootId).Keys.Where(id => id != rootId))
        {
            result.TryAdd(id, new Relation("Distant in-law"));
        }

        return result;

        IEnumerable<int> Parents(Person p) => p.ParentIds.Where(byId.ContainsKey);

        // Breadth-first, so that the shortest way counts when someone is related in several ways.
        Dictionary<int, Path> BloodRelatives(int start)
        {
            var found = new Dictionary<int, Path>();
            var seen = new HashSet<(int Id, bool Down)> { (start, false) };
            var queue = new Queue<(int Id, Path Path)>();
            queue.Enqueue((start, new Path(0, 0)));
            while (queue.Count > 0)
            {
                var (id, path) = queue.Dequeue();
                found.TryAdd(id, path);

                // Once down from an ancestor, the way only leads to further descendants.
                if (path.Down == 0)
                {
                    foreach (var parent in Parents(byId[id]).Where(p => seen.Add((p, false))))
                    {
                        queue.Enqueue((parent, path with { Up = path.Up + 1, ViaFather = path.ViaFather ?? byId[id].FatherId == parent }));
                    }
                }

                foreach (var child in children[id].Where(c => seen.Add((c, true))))
                {
                    queue.Enqueue((child, path with { Down = path.Down + 1 }));
                }
            }

            return found;
        }

        // Only when both parents of both are known; otherwise the missing one may well be the same.
        bool IsHalfSibling(Person p) =>
            p.FatherId is not null && p.MotherId is not null && root.FatherId is not null && root.MotherId is not null &&
            (p.FatherId == root.FatherId) != (p.MotherId == root.MotherId);
    }

    /// <summary>
    /// The name of a blood relative, e.g. (1, 0) is a parent, (1, 1) a sibling, (2, 1) an uncle or aunt.
    /// <paramref name="viaFather"/> tells the parents of the father and of the mother apart, if it is known.
    /// </summary>
    public static Relation Blood(int up, int down, Sex sex, bool half = false, bool? viaFather = null)
    {
        var degree = up + down;
        return (up, down) switch
        {
            (1, 0) => By("Father", "Mother", "Parent"),
            // Danish has words of its own for them (farfar, mormor …); the other languages call them grandfather and grandmother.
            (2, 0) when viaFather == true => By("Father's father", "Father's mother", "Grandparent"),
            (2, 0) when viaFather == false => By("Mother's father", "Mother's mother", "Grandparent"),
            (2, 0) => By("Grandfather", "Grandmother", "Grandparent"),
            (3, 0) => By("Great-grandfather", "Great-grandmother", "Great-grandparent"),
            (4, 0) => By("Great-great-grandfather", "Great-great-grandmother", "Great-great-grandparent"),
            (_, 0) => By("{0}× great-grandfather", "{0}× great-grandmother", "{0}× great-grandparent", up - 2),
            (0, 1) => By("Son", "Daughter", "Child"),
            (0, 2) => By("Grandson", "Granddaughter", "Grandchild"),
            (0, 3) => By("Great-grandson", "Great-granddaughter", "Great-grandchild"),
            (0, _) => By("{0}× great-grandson", "{0}× great-granddaughter", "{0}× great-grandchild", down - 2),
            (1, 1) => half ? By("Half-brother", "Half-sister", "Half-sibling") : By("Brother", "Sister", "Sibling"),
            (1, 2) => By("Nephew", "Niece", "Nephew or niece"),
            (1, 3) => By("Grandnephew", "Grandniece", "Grandnephew or grandniece"),
            (1, _) => By("{0}× great-grandnephew", "{0}× great-grandniece", "{0}× great-grandnephew or -niece", down - 3),
            (2, 1) => By("Uncle", "Aunt", "Uncle or aunt"),
            (3, 1) => By("Great-uncle", "Great-aunt", "Great-uncle or great-aunt"),
            (_, 1) => By("{0}× great-grand-uncle", "{0}× great-grand-aunt", "{0}× great-grand-uncle or -aunt", up - 3),
            // Children of a great-uncle or great-aunt: German has a word of its own; SharedResource.en.resx calls them cousins, 1× removed.
            (3, 2) => By("Parent's cousin (male)", "Parent's cousin (female)", "Parent's cousin"),
            _ => Cousin(),
        };

        Relation By(string male, string female, string unknown, int? number = null) => new(Choose(sex, male, female, unknown), degree, number);

        Relation Cousin()
        {
            var level = Math.Min(up, down) - 1;
            // Only some languages tell male and female cousins apart; SharedResource.en.resx says "Cousin" for all.
            var cousin = level == 1
                ? By("Cousin (male)", "Cousin (female)", "Cousin")
                : By("Cousin of degree {0} (male)", "Cousin of degree {0} (female)", "Cousin of degree {0}", level);
            return up == down ? cousin : new Relation("{0}, {1}× removed", degree, Math.Abs(up - down), cousin);
        }
    }

    private static Relation Spouse(Sex sex, bool divorced) => new(divorced
        ? Choose(sex, "Ex-husband", "Ex-wife", "Ex-spouse")
        : Choose(sex, "Husband", "Wife", "Spouse"));

    private static Relation SpouseOfRelative(int up, int down, Sex sex) => (up, down) switch
    {
        (1, 0) => new(Choose(sex, "Stepfather", "Stepmother", "Step-parent"), 1),
        (0, 1) => new(Choose(sex, "Son-in-law", "Daughter-in-law", "Child-in-law"), 1),
        (1, 1) => SiblingInLaw(sex),
        _ => ByMarriage(up, down, sex),
    };

    private static Relation RelativeOfSpouse(int up, int down, Sex sex, bool? viaFather) => (up, down) switch
    {
        (1, 0) => new(Choose(sex, "Father-in-law", "Mother-in-law", "Parent-in-law"), 1),
        (0, 1) => new(Choose(sex, "Stepson", "Stepdaughter", "Stepchild"), 1),
        (1, 1) => SiblingInLaw(sex),
        _ => ByMarriage(up, down, sex, viaFather),
    };

    private static Relation SiblingInLaw(Sex sex) => new(Choose(sex, "Brother-in-law", "Sister-in-law", "Sibling-in-law"), 2);

    private static Relation ByMarriage(int up, int down, Sex sex, bool? viaFather = null) =>
        new("{0} (by marriage)", up + down, Inner: Blood(up, down, sex, viaFather: viaFather));

    private static string Choose(Sex sex, string male, string female, string unknown) => sex switch
    {
        Sex.Male => male,
        Sex.Female => female,
        _ => unknown,
    };
}
