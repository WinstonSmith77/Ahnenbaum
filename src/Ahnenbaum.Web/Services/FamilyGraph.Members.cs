using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>Who belongs to the family of a person, and to the parts of it that can be shown.</summary>
public static partial class FamilyGraph
{
    /// <summary>Ids of everyone connected to <paramref name="rootId"/>, with their generation relative to it (parents -1, children +1).</summary>
    public static Dictionary<int, int> Connected(IReadOnlyCollection<Person> people, IReadOnlyCollection<Marriage> marriages, int rootId)
    {
        var byId = people.ToDictionary(p => p.Id);
        var generations = new Dictionary<int, int>();
        if (!byId.ContainsKey(rootId))
        {
            return generations;
        }

        var children = ChildrenOf(people, byId);
        var spouses = SpousesOf(marriages, byId);

        // Breadth-first, so that each person gets the generation of their closest path to the root.
        var queue = new Queue<int>();
        generations[rootId] = 0;
        queue.Enqueue(rootId);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            var person = byId[id];
            var generation = generations[id];

            foreach (var parent in person.ParentIds.Where(byId.ContainsKey))
            {
                Visit(parent, generation - 1);
            }

            foreach (var child in children[id])
            {
                Visit(child, generation + 1);
            }

            foreach (var spouse in spouses[id])
            {
                Visit(spouse, generation);
            }
        }

        return generations;

        void Visit(int id, int generation)
        {
            if (generations.TryAdd(id, generation))
            {
                queue.Enqueue(id);
            }
        }
    }

    /// <summary>The first person entered of the largest group of connected people (of the older one, if two are equally large); null without people.</summary>
    public static int? LargestFamily(IReadOnlyCollection<Person> people, IReadOnlyCollection<Marriage> marriages)
    {
        var byId = people.ToDictionary(p => p.Id);
        var children = ChildrenOf(people, byId);
        var spouses = SpousesOf(marriages, byId);
        var seen = new HashSet<int>();
        var (first, size) = ((int?)null, 0);
        foreach (var id in byId.Keys.Order())
        {
            if (seen.Contains(id))
            {
                continue;
            }

            var family = Reach([id], i => byId[i].ParentIds.Where(byId.ContainsKey).Concat(children[i]).Concat(spouses[i]));
            seen.UnionWith(family);
            if (family.Count > size)
            {
                (first, size) = (id, family.Count);
            }
        }

        return first;
    }

    /// <summary>The person and their ancestors: parents, grandparents and so on, without siblings, other spouses or descendants;
    /// or only those of one <paramref name="side"/>: the mother or the father with all their ancestors.
    /// With <paramref name="otherSpouses"/> (all marriages) also whom these ancestors married besides the other parent, without their families.</summary>
    public static List<Person> OnlyAncestors(IReadOnlyCollection<Person> people, int rootId, AncestorSide side = AncestorSide.Both,
        IReadOnlyCollection<Marriage>? otherSpouses = null)
    {
        var byId = people.ToDictionary(p => p.Id);
        if (!byId.TryGetValue(rootId, out var root))
        {
            return [];
        }

        var start = side switch
        {
            AncestorSide.Maternal => root.MotherId,
            AncestorSide.Paternal => root.FatherId,
            _ => rootId,
        };
        var shown = start is int id && byId.ContainsKey(id) ? AncestorsOf(id, byId) : [];
        if (otherSpouses is not null)
        {
            var spouses = SpousesOf(otherSpouses, byId);
            // Not those who are ancestors themselves: with one side only, the other parent stays left out.
            var ancestors = AncestorsOf(rootId, byId);
            shown.UnionWith(shown.Where(id => id != rootId).SelectMany(id => spouses[id]).Where(id => !ancestors.Contains(id)).ToList());
        }

        shown.Add(rootId);
        return people.Where(p => shown.Contains(p.Id)).ToList();
    }

    /// <summary>The person and their descendants: children, grandchildren and so on, without the spouses.</summary>
    public static List<Person> OnlyChildren(IReadOnlyCollection<Person> people, int rootId)
    {
        var byId = people.ToDictionary(p => p.Id);
        if (!byId.ContainsKey(rootId))
        {
            return [];
        }

        var children = ChildrenOf(people, byId);
        var shown = Reach([rootId], id => children[id]);
        return people.Where(p => shown.Contains(p.Id)).ToList();
    }

    /// <summary>The person with all their ancestors and all their descendants, without siblings and without spouses who are neither;
    /// of the ancestors only those of one <paramref name="side"/>, if wanted.</summary>
    public static List<Person> OnlyAncestorsAndChildren(IReadOnlyCollection<Person> people, int rootId, AncestorSide side = AncestorSide.Both)
    {
        var shown = OnlyAncestors(people, rootId, side).Concat(OnlyChildren(people, rootId)).Select(p => p.Id).ToHashSet();
        return people.Where(p => shown.Contains(p.Id)).ToList();
    }

    /// <summary>
    /// The person's blood relatives (their ancestors and all descendants of those) and the partners of these,
    /// but not the partners' own families.
    /// </summary>
    public static List<Person> WithoutInLaws(IReadOnlyCollection<Person> people, IReadOnlyCollection<Marriage> marriages, int rootId)
    {
        var byId = people.ToDictionary(p => p.Id);
        if (!byId.ContainsKey(rootId))
        {
            return [];
        }

        var children = ChildrenOf(people, byId);
        var relatives = Reach(AncestorsOf(rootId, byId), id => children[id]);

        var spouses = SpousesOf(marriages, byId);
        var shown = relatives.Concat(relatives.SelectMany(id => spouses[id])).ToHashSet();
        // Parents of a common child belong together even without a marriage.
        shown.UnionWith(relatives.SelectMany(id => children[id]).SelectMany(id => byId[id].ParentIds));
        return people.Where(p => shown.Contains(p.Id)).ToList();
    }

    /// <summary>The ids of the person and all their ancestors.</summary>
    private static HashSet<int> AncestorsOf(int rootId, Dictionary<int, Person> byId) =>
        Reach([rootId], id => byId[id].ParentIds.Where(byId.ContainsKey));

    /// <summary>Everyone found by following <paramref name="next"/> again and again, including the start.</summary>
    private static HashSet<int> Reach(IEnumerable<int> start, Func<int, IEnumerable<int>> next)
    {
        var found = start.ToHashSet();
        var open = new Stack<int>(found);
        while (open.Count > 0)
        {
            foreach (var id in next(open.Pop()))
            {
                if (found.Add(id))
                {
                    open.Push(id);
                }
            }
        }

        return found;
    }

    private static ILookup<int, int> ChildrenOf(IEnumerable<Person> people, Dictionary<int, Person> byId) => people
        .SelectMany(p => p.ParentIds.Where(byId.ContainsKey).Distinct(), (p, parent) => (Parent: parent, Child: p.Id))
        .ToLookup(x => x.Parent, x => x.Child);

    private static ILookup<int, int> SpousesOf(IEnumerable<Marriage> marriages, Dictionary<int, Person> byId) => marriages
        .Where(m => byId.ContainsKey(m.Person1Id) && byId.ContainsKey(m.Person2Id))
        .SelectMany(m => new[] { (m.Person1Id, m.Person2Id), (m.Person2Id, m.Person1Id) })
        .ToLookup(x => x.Item1, x => x.Item2);
}
