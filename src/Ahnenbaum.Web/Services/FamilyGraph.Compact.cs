using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// The compact tree: a row is no longer a generation. Crowded generations are spread over several rows, and partners move up or down to where there is room,
/// but children always stay below their parents. A line that passes a row on its way has a place of its own there (a trunk), so that it crosses no card.
/// </summary>
public static partial class FamilyGraph
{
    /// <summary>The room on both sides of a line between the cards.</summary>
    private const double TrunkGap = 24;

    /// <summary>
    /// Whom or what each card is connected to above and below, by id. Trunks have negative ids, <see cref="Trunks"/> lists those of a family from top to bottom
    /// by the <see cref="FamilyKey"/> of the parents.
    /// </summary>
    private sealed record Links(Dictionary<int, List<int>> Above, Dictionary<string, List<int>> Trunks)
    {
        /// <summary>Only those who have someone below them.</summary>
        public Dictionary<int, List<int>> Below { get; } =
            Above.SelectMany(a => a.Value.Distinct().Select(above => (above, a.Key))).GroupBy(l => l.above, l => l.Key).ToDictionary(g => g.Key, g => g.ToList());
    }

    private static bool IsTrunk(int id) => id < 0;

    private static List<int> ParentsOf(Person person, Dictionary<int, Person> byId) => person.ParentIds.Where(byId.ContainsKey).Distinct().Order().ToList();

    private static string FamilyKey(List<int> parents) => string.Join(',', parents);

    /// <summary>Everyone directly below their parents, for the tree with a row for each generation.</summary>
    private static Links DirectLinks(Dictionary<int, Person> byId) => new(byId.Values.ToDictionary(p => p.Id, p => ParentsOf(p, byId)), []);

    /// <summary>The tree with a row for each generation.</summary>
    private static Tree Usual(Dictionary<int, Person> byId, List<List<List<int>>> generations, double cardWidth,
        SiblingOrder? siblings = null, Dictionary<int, double>? places = null)
    {
        var links = DirectLinks(byId);
        var (rows, x) = new Arrangement(links, cardWidth, siblings).Best(generations, places);
        return new Tree(rows, x, links);
    }

    /// <summary>
    /// Tries rows of different lengths, and families closer together or not, and takes the tree that can be shown largest in a usual window.
    /// The <paramref name="usual"/> tree is one of them, so that it never gets smaller.
    /// With <paramref name="heights"/>, which finds them for a tree, the cards may leave their rows.
    /// </summary>
    private static Tree Compacted(Dictionary<int, Person> byId, List<List<List<int>>> generations, double cardWidth, SiblingOrder siblings, Tree usual,
        Func<Tree, Heights>? heights = null)
    {
        // Enough to try every length for usual families: one card more or less in a row can keep a generation together or tear it apart.
        const int MostLengths = 20;
        const int Finalists = 4;
        // Without rows a tree with more cards above each other gets hardly higher, so it is worth it to make it as narrow as its fullest row.
        (double Pull, double Squeeze)[] ways = heights is null ? [(0, 0), (.15, 0), (.35, 0)] : [(0, 0), (.15, 0), (0, 1), (0, 1.05)];

        var shortest = generations.Max(row => row.Max(cluster => cluster.Count));
        var longest = generations.Max(row => row.Sum(cluster => cluster.Count));
        var step = Math.Max(1, (int)Math.Ceiling((longest - shortest) / (double)MostLengths));
        var tried = new HashSet<string>();
        var candidates = new List<(List<List<List<int>>> Start, Links Links, double Pull, double Squeeze, (double Size, double Turned) Estimate)>();
        for (var length = longest; length >= shortest; length -= step)
        {
            var spread = Spread(byId, generations, length);
            if (!tried.Add(string.Join('|', spread.Select(row => string.Join(',', row.Select(cluster => cluster[0]))))))
            {
                continue;
            }

            var (start, links) = WithTrunks(byId, spread);
            candidates.AddRange(ways.Select(way => (start, links, way.Pull, way.Squeeze, FirstSize(start, links, way.Pull, way.Squeeze))));
        }

        // Trying several orders takes long, so only for those that look best with the first one.
        var best = usual with { Heights = heights?.Invoke(usual) };
        var bestSize = Sum(Size(best));
        var finalists = candidates.OrderBy(c => c.Estimate.Size + c.Estimate.Turned).Take(Finalists);
        if (heights is not null)
        {
            // Another order may put the siblings back on their sides.
            finalists = finalists.Union(candidates.OrderBy(c => c.Estimate.Size).Take(Finalists));
        }

        foreach (var (start, links, pull, squeeze, _) in finalists)
        {
            var (rows, x) = new Arrangement(links, cardWidth, siblings, pull, quick: true, squeeze).Best(Copy(start));
            var tree = new Tree(rows, x, links);
            tree = tree with { Heights = heights?.Invoke(tree) };
            var size = Sum(Size(tree));
            if (size < bestSize)
            {
                (best, bestSize) = (tree, size);
            }
        }

        return best;

        // Arranging changes the order in the rows.
        static List<List<List<int>>> Copy(List<List<List<int>>> rows) => rows.ConvertAll(row => row.ConvertAll(cluster => cluster.ToList()));

        static double Sum((double Size, double Turned) cost) => cost.Size + cost.Turned;

        (double Size, double Turned) FirstSize(List<List<List<int>>> start, Links links, double pull, double squeeze)
        {
            var rows = Copy(start);
            var x = new Arrangement(links, cardWidth, siblings, pull, squeeze: squeeze).Arrange(rows);
            var tree = new Tree(rows, x, links);
            return Size(tree with { Heights = heights?.Invoke(tree) });
        }

        (double Size, double Turned) Size(Tree tree)
        {
            var (rows, x, _, free) = tree;
            // How many times wider than high the window with the tree is, about.
            const double WindowRatio = 2.5;
            var width = x.Values.Max() - x.Values.Min() + cardWidth;
            var height = free is null ? rows.Count * (CardHeight + VerticalGap) : free.Y.Values.Max() + CardHeight + 2 * Margin;
            // The larger one decides how small the tree has to be shown; the other one only between nearly equal trees.
            return (Math.Max(width, height * WindowRatio) + (width + height) * .05, siblings.Count(rows, x).Turned * TurnedSiblings * cardWidth);
        }
    }

    /// <summary>Rows with at most <paramref name="length"/> cards (more only for partners who stay together), in which all children are below their parents.</summary>
    private static List<List<List<int>>> Spread(Dictionary<int, Person> byId, List<List<List<int>>> generations, int length)
    {
        const int Passes = 6;
        var clusters = generations.SelectMany((row, r) => row.Select(cluster => (Ids: cluster, Generation: r))).ToList();
        var clusterOf = clusters.SelectMany((c, i) => c.Ids.Select(id => (id, i))).ToDictionary(t => t.id, t => t.i);
        // Only parents of an older generation: in a family with a loop or a marriage between generations nobody would find a place otherwise.
        var parents = clusters.ConvertAll(c => c.Ids.SelectMany(id => ParentsOf(byId[id], byId)).Select(p => clusterOf[p])
            .Where(p => clusters[p].Generation < c.Generation).Distinct().ToList());
        var children = parents.SelectMany((list, child) => list.Select(parent => (parent, child))).ToLookup(t => t.parent, t => t.child);

        // Those without children first, right below their parents: the others are then closer to their children.
        var rowOf = new int[clusters.Count];
        var used = new List<int>();
        foreach (var generation in Enumerable.Range(0, clusters.Count).GroupBy(i => clusters[i].Generation).OrderBy(g => g.Key))
        {
            used.Add(0);
            foreach (var i in generation.OrderBy(i => children[i].Any()))
            {
                if (used[^1] > 0 && used[^1] + clusters[i].Ids.Count > length)
                {
                    used.Add(0);
                }

                rowOf[i] = used.Count - 1;
                used[^1] += clusters[i].Ids.Count;
            }
        }

        // Then each moves to the row with the shortest lines, if there is room.
        for (var pass = 0; pass < Passes; pass++)
        {
            for (var i = 0; i < clusters.Count; i++)
            {
                var above = parents[i].ConvertAll(p => rowOf[p]);
                var below = children[i].Select(c => rowOf[c]).ToList();
                if (above.Count + below.Count == 0)
                {
                    continue;
                }

                var first = above.Count > 0 ? above.Max() + 1 : 0;
                var last = below.Count > 0 ? below.Min() - 1 : used.Count - 1;
                var size = clusters[i].Ids.Count;
                var current = rowOf[i];
                var target = Enumerable.Range(first, last - first + 1)
                    .Where(r => r == current || used[r] + size <= length)
                    .OrderBy(r => above.Sum(a => r - a) + below.Sum(b => b - r))
                    .ThenBy(r => Math.Abs(r - current))
                    .First();
                used[current] -= size;
                used[target] += size;
                rowOf[i] = target;
            }
        }

        return Enumerable.Range(0, clusters.Count).GroupBy(i => rowOf[i]).OrderBy(g => g.Key).Select(g => g.Select(i => clusters[i].Ids).ToList()).ToList();
    }

    /// <summary>Adds the trunks: one for each family in each row between the parents and their lowest child.</summary>
    private static (List<List<List<int>>> Rows, Links Links) WithTrunks(Dictionary<int, Person> byId, List<List<List<int>>> spread)
    {
        var rows = spread.ConvertAll(row => row.ToList());
        var places = spread.SelectMany((row, r) => row.SelectMany((cluster, c) => cluster.Select((id, i) => (id, Place: (Row: r, Cluster: c, Position: i)))))
            .ToDictionary(t => t.id, t => t.Place);
        var above = byId.Values.ToDictionary(p => p.Id, p => ParentsOf(p, byId));
        var trunks = new Dictionary<string, List<int>>();
        var next = -1;
        foreach (var family in byId.Values.Where(p => above[p.Id].Count > 0).GroupBy(p => FamilyKey(above[p.Id])).ToList())
        {
            var parents = above[family.First().Id];
            var place = places[parents[0]];
            // Other parents are not drawn as a couple, each has a line of their own (see ChildLines).
            var together = parents.TrueForAll(p => places[p].Row == place.Row && places[p].Cluster == place.Cluster && Math.Abs(places[p].Position - place.Position) <= 1);
            var lowest = family.Max(child => places[child.Id].Row);
            if (!together || lowest < place.Row + 2)
            {
                continue;
            }

            var trunk = new List<int>();
            for (var r = place.Row + 1; r < lowest; r++)
            {
                above[next] = trunk.Count > 0 ? [trunk[^1]] : parents;
                rows[r].Add([next]);
                trunk.Add(next--);
            }

            trunks[family.Key] = trunk;
            foreach (var child in family.Where(child => places[child.Id].Row >= place.Row + 2))
            {
                above[child.Id] = [trunk[places[child.Id].Row - place.Row - 2]];
            }
        }

        return (rows, new Links(above, trunks));
    }
}
