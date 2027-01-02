using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// The order and the places of the cards in their rows. A row is a list of clusters: partners who stay side by side,
/// each cluster with the ids of its people from left to right.
/// </summary>
public static partial class FamilyGraph
{
    /// <summary>The cost of two siblings who changed sides, in cards: so much that it only happens if nothing else is possible.</summary>
    private const double TurnedSiblings = 10;

    /// <summary>The cards of each row from left to right, their left edges, what they are connected to and, in the ultracompact tree, their heights.</summary>
    private sealed record Tree(List<List<List<int>>> Rows, Dictionary<int, double> X, Links Links, Heights? Heights = null);

    /// <summary>
    /// The order of the whole family, whoever of it is selected: it is found from the person entered first, with cards of the usual width
    /// (nicknames, and with them the width, depend on who is selected). Otherwise siblings would change sides when another one is selected.
    /// </summary>
    private static (Dictionary<int, int> Generations, List<List<List<int>>> Rows, Dictionary<int, double> X) OrderOfEveryone(
        IReadOnlyCollection<Person> everyone, IReadOnlyCollection<Marriage> marriages, int rootId)
    {
        var generations = Connected(everyone, marriages, Connected(everyone, marriages, rootId).Keys.Min());
        var byId = everyone.Where(p => generations.ContainsKey(p.Id)).ToDictionary(p => p.Id);
        var shown = marriages.Where(m => byId.ContainsKey(m.Person1Id) && byId.ContainsKey(m.Person2Id)).ToList();
        var (rows, x, _, _) = Usual(byId, StartingRows(byId, shown, generations), CardWidth);
        return (generations, rows, x);
    }

    /// <summary>Which of two siblings is on the left in the tree of the whole family (<paramref name="usual"/>).</summary>
    private sealed class SiblingOrder(Dictionary<int, Person> byId, Dictionary<int, double> usual)
    {
        private readonly List<(int Left, int Right)> pairs = byId.Values
            .Select(p => (p.Id, Parents: ParentsOf(p, byId))).Where(p => p.Parents.Count > 0)
            .GroupBy(p => FamilyKey(p.Parents), p => p.Id)
            .Select(family => family.OrderBy(id => usual[id]).ToList())
            .SelectMany(family => family.SelectMany((left, i) => family.Skip(i + 1).Select(right => (left, right))))
            .ToList();

        /// <summary>How many pairs of siblings in the same row changed sides, and how many did not.</summary>
        public (int Turned, int Kept) Count(List<List<List<int>>> rows, Dictionary<int, double> x)
        {
            var rowOf = rows.SelectMany((row, r) => row.SelectMany(cluster => cluster).Select(id => (id, r))).ToDictionary(t => t.id, t => t.r);
            var sameRow = pairs.Where(p => rowOf[p.Left] == rowOf[p.Right]).ToList();
            var turned = sameRow.Count(p => x[p.Left] > x[p.Right]);
            return (turned, sameRow.Count - turned);
        }
    }

    /// <summary>One row per generation, the oldest first, in the order in which the people are found from the person in the middle.</summary>
    private static List<List<List<int>>> StartingRows(Dictionary<int, Person> byId, List<Marriage> shown, Dictionary<int, int> generations)
    {
        // Partners are kept next to each other: married couples and the parents of a common child.
        var partners = new Dictionary<int, HashSet<int>>();
        void Partner(int a, int b)
        {
            if (a == b || generations[a] != generations[b])
            {
                return;
            }

            (partners.TryGetValue(a, out var pa) ? pa : partners[a] = []).Add(b);
            (partners.TryGetValue(b, out var pb) ? pb : partners[b] = []).Add(a);
        }
        foreach (var m in shown)
        {
            Partner(m.Person1Id, m.Person2Id);
        }

        foreach (var p in byId.Values)
        {
            if (p.FatherId is int f && p.MotherId is int mo && byId.ContainsKey(f) && byId.ContainsKey(mo))
            {
                Partner(f, mo);
            }
        }

        // Discovery order (breadth-first from the root) is the starting order within each row.
        return generations.Keys
            .GroupBy(id => generations[id])
            .OrderBy(g => g.Key)
            .Select(g => Clusters(g.ToList(), partners, byId))
            .ToList();
    }

    /// <summary>Groups a row into clusters of partners, each ordered as a chain (e.g. first spouse, person, second spouse).</summary>
    private static List<List<int>> Clusters(List<int> row, Dictionary<int, HashSet<int>> partners, Dictionary<int, Person> byId)
    {
        var done = new HashSet<int>();
        var clusters = new List<List<int>>();
        foreach (var id in row)
        {
            if (done.Contains(id))
            {
                continue;
            }

            // Collect the whole cluster first, then walk it from an end.
            var members = new List<int>();
            var stack = new Stack<int>([id]);
            var seen = new HashSet<int> { id };
            while (stack.Count > 0)
            {
                var m = stack.Pop();
                members.Add(m);
                foreach (var p in partners.GetValueOrDefault(m, []))
                {
                    if (seen.Add(p))
                    {
                        stack.Push(p);
                    }
                }
            }

            var start = members
                .OrderBy(m => partners.GetValueOrDefault(m, []).Count)
                .ThenBy(m => byId[m].Sex == Sex.Male ? 0 : 1)
                .ThenBy(m => m)
                .First();
            var chain = new List<int>();
            Walk(start);
            clusters.Add(chain);
            done.UnionWith(chain);

            void Walk(int m)
            {
                if (chain.Contains(m))
                {
                    return;
                }

                chain.Add(m);
                foreach (var p in partners.GetValueOrDefault(m, []).OrderBy(p => p))
                {
                    Walk(p);
                }
            }
        }

        return clusters;
    }

    /// <summary>A copy of the row in another order, always the same one for the same <paramref name="seed"/>.</summary>
    private static List<List<int>> Shuffled(List<List<int>> row, int seed)
    {
        var result = row.Select(cluster => cluster.ToList()).ToList();
        // Spread over all bits, as neighbouring seeds would give nearly the same orders.
        var state = unchecked((uint)seed * 2654435769);
        state = unchecked((state ^ (state >> 15)) * 2246822519);
        for (var i = result.Count - 1; i > 0; i--)
        {
            // A simple generator (Numerical Recipes); its upper bits are the random ones.
            state = unchecked(state * 1664525 + 1013904223);
            var j = (int)((state >> 16) % (uint)(i + 1));
            (result[i], result[j]) = (result[j], result[i]);
        }

        return result;
    }

    /// <summary>
    /// Finds an order of the rows with short lines, and the left edge of everyone.
    /// <paramref name="pull"/> (0 to 1) draws all families to the middle of the tree, which makes it less wide, but the lines less straight.
    /// <paramref name="quick"/> tries fewer orders, as the compact tree is arranged many times. Siblings stay in the order of <paramref name="siblings"/> if possible.
    /// <paramref name="squeeze"/> keeps all rows within the width of the fullest one times this number; 0 lets them stick out as far as they like.
    /// </summary>
    private sealed class Arrangement(Links links, double cardWidth, SiblingOrder? siblings = null, double pull = 0, bool quick = false, double squeeze = 0)
    {
        private const int Sweeps = 4;
        /// <summary>How often the rows are moved together in the end; more hardly changes anything.</summary>
        private const int SettlingSweeps = 10;
        /// <summary>How many starting orders are tried for a usual family; fewer for a very large one, see <see cref="PeopleArranged"/>.</summary>
        private const int MostTries = 24;
        private const int QuickTries = 6;
        /// <summary>About how many cards are arranged in all tries together, so that a very large family does not take long.</summary>
        private const int PeopleArranged = 4000;

        // Used again by each call of Place, which would otherwise make them anew for every row.
        private readonly List<(List<int> Cluster, double? Center, double Weight, int Index)> sorted = [];
        private readonly List<double> offsets = [];
        private readonly List<(double Shift, double Weight, int Count)> blocks = [];

        private double Width(int id) => IsTrunk(id) ? 0 : cardWidth;

        private double WidthOf(List<int> cluster)
        {
            var width = 0.0;
            foreach (var id in cluster)
            {
                width += Width(id);
            }

            return width + (cluster.Count - 1) * HorizontalGap;
        }

        /// <summary>The width of a row without spare room.</summary>
        private double WidthOf(List<List<int>> row) =>
            row.Sum(WidthOf) + row.Zip(row.Skip(1), Gap).Sum();

        /// <summary>The room between two clusters that are side by side.</summary>
        private static double Gap(List<int> left, List<int> right) => IsTrunk(left[0]) || IsTrunk(right[0]) ? TrunkGap : HorizontalGap;

        /// <summary>
        /// Where the families end up depends on the order they start in. So several are tried, always the same ones,
        /// and the one with the shortest lines and the least width is taken.
        /// </summary>
        /// <param name="rows">The order to start from.</param>
        /// <param name="places">If given, this order is tried as it is too, with these left edges (for cards of the usual width): it keeps all siblings on their sides.</param>
        public (List<List<List<int>>> Rows, Dictionary<int, double> X) Best(List<List<List<int>>> rows, Dictionary<int, double>? places = null)
        {
            var known = rows.ConvertAll(row => row.ConvertAll(cluster => cluster.ToList()));
            var x = Arrange(rows);
            var tries = Math.Clamp(PeopleArranged / links.Above.Count, 1, quick ? QuickTries : MostTries);
            var (start, best) = (rows, Cost(rows, x));
            for (var attempt = 1; attempt < tries; attempt++)
            {
                var otherRows = start.Select((row, r) => Shuffled(row, attempt * 31 + r)).ToList();
                var otherX = Arrange(otherRows);
                var cost = Cost(otherRows, otherX);
                // Clearly better, not just by rounding.
                if (cost < best - 1)
                {
                    (rows, x, best) = (otherRows, otherX, cost);
                }
            }

            if (places is not null && Settled(known, places) is var knownX && Cost(known, knownX) < best)
            {
                return (known, knownX);
            }

            return (rows, x);
        }

        /// <summary>Orders the rows (in place) and gives everyone their left edge.</summary>
        public Dictionary<int, double> Arrange(List<List<List<int>>> rows)
        {
            var x = new Dictionary<int, double>();
            foreach (var row in rows)
            {
                Place(row, x, _ => null);
            }

            // Barycenter heuristic: move each family below its parents and above its children, a few times in both directions.
            for (var sweep = 0; sweep < Sweeps; sweep++)
            {
                for (var r = rows.Count - 2; r >= 0; r--)
                {
                    Place(rows[r], x, cluster => ChildrenCenter(cluster, x));
                }

                for (var r = 1; r < rows.Count; r++)
                {
                    foreach (var cluster in rows[r])
                    {
                        if (cluster.Count > 1 && Center(links.Above[cluster[0]], x) > Center(links.Above[cluster[^1]], x))
                        {
                            cluster.Reverse();
                        }
                    }

                    Place(rows[r], x, cluster => ParentsCenter(cluster, x));
                }
            }

            Settle(rows, x);
            if (siblings?.Count(rows, x) is var (turned, kept) && turned > kept)
            {
                Mirror(rows, x);
            }

            return x;
        }

        /// <summary>The left edges for rows whose order is final, from those they had with cards of the usual width.</summary>
        public Dictionary<int, double> Settled(List<List<List<int>>> rows, Dictionary<int, double> usual)
        {
            var x = usual.ToDictionary(p => p.Key, p => p.Value * (cardWidth + HorizontalGap) / (CardWidth + HorizontalGap));
            Settle(rows, x);
            return x;
        }

        private void Mirror(List<List<List<int>>> rows, Dictionary<int, double> x)
        {
            foreach (var row in rows)
            {
                row.Reverse();
                row.ForEach(cluster => cluster.Reverse());
            }

            foreach (var id in x.Keys.ToList())
            {
                x[id] = -x[id] - Width(id);
            }
        }

        /// <summary>
        /// While the order is sought each row only follows the one above it. Once it is found, each family moves between its parents and its children, which closes gaps.
        /// </summary>
        private void Settle(List<List<List<int>>> rows, Dictionary<int, double> x)
        {
            var most = squeeze > 0 ? rows.Max(WidthOf) * squeeze : (double?)null;
            var center = (x.Values.Min() + x.Values.Max() + cardWidth) / 2;
            for (var sweep = 0; sweep < SettlingSweeps; sweep++)
            {
                var middle = (x.Values.Min() + x.Values.Max() + cardWidth) / 2;
                foreach (var row in rows.AsEnumerable().Reverse().Concat(rows))
                {
                    Place(row, x, cluster => RelativesCenter(cluster) * (1 - pull) + middle * pull, keepOrder: true,
                        most is double m ? (center - m / 2, center + m / 2) : null);
                }
            }

            Straighten(rows, x);

            double? RelativesCenter(List<int> cluster)
            {
                var (parents, children) = (ParentsCenter(cluster, x), ChildrenCenter(cluster, x));
                return parents is double p && children is double c ? (p + c) / 2 : parents ?? children;
            }
        }

        /// <summary>
        /// A trunk needs no more than to lie between where its line comes from and where it goes. The pull to the middle, or the average of many children,
        /// can leave it further out, where nothing is in its way: it moves back as far as its neighbours in the row allow, so that no card moves.
        /// </summary>
        private void Straighten(List<List<List<int>>> rows, Dictionary<int, double> x)
        {
            // A trunk may follow the next one of its line, and make room for its neighbour.
            for (var sweep = 0; sweep < SettlingSweeps; sweep++)
            {
                foreach (var row in rows)
                {
                    for (var i = 0; i < row.Count; i++)
                    {
                        var id = row[i][0];
                        if (!IsTrunk(id) || ParentsCenter(row[i], x) is not double from)
                        {
                            continue;
                        }

                        var to = links.Below[id].ConvertAll(c => x[c] + Width(c) / 2);
                        var wanted = Math.Clamp(x[id], Math.Min(from, to.Min()), Math.Max(from, to.Max()));
                        var least = i > 0 ? x[row[i - 1][^1]] + Width(row[i - 1][^1]) + TrunkGap : double.MinValue;
                        var most = i + 1 < row.Count ? x[row[i + 1][0]] - TrunkGap : double.MaxValue;
                        // The neighbours are just this far apart, apart from rounding.
                        x[id] = Math.Clamp(wanted, least, Math.Max(least, most));
                    }
                }
            }
        }

        // The middle of the cards, not their left edges: otherwise each pass moves the families sideways, away from those without such relatives.
        // These run hundreds of thousands of times for a tree, so they add up without making lists.
        private double? ParentsCenter(List<int> cluster, Dictionary<int, double> x)
        {
            var (sum, count) = (0.0, 0);
            foreach (var id in cluster)
            {
                foreach (var parent in links.Above[id])
                {
                    sum += MiddleOf(parent, x, cardWidth);
                    count++;
                }
            }

            return count == 0 ? null : sum / count;
        }

        private double? ChildrenCenter(List<int> cluster, Dictionary<int, double> x)
        {
            var (sum, count) = (0.0, 0);
            for (var i = 0; i < cluster.Count; i++)
            {
                if (!links.Below.TryGetValue(cluster[i], out var children))
                {
                    continue;
                }

                foreach (var child in children)
                {
                    // A child of two partners counts once.
                    if (i == 0 || !HasParentAmong(child, cluster, i))
                    {
                        sum += MiddleOf(child, x, cardWidth);
                        count++;
                    }
                }
            }

            return count == 0 ? null : sum / count;
        }

        /// <summary>Whether one of the first <paramref name="count"/> people of the cluster is a parent of the child.</summary>
        private bool HasParentAmong(int child, List<int> cluster, int count)
        {
            var parents = links.Above[child];
            for (var i = 0; i < count; i++)
            {
                if (parents.Contains(cluster[i]))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The average middle of these cards, or null without any.</summary>
        private double? Center(List<int> ids, Dictionary<int, double> x)
        {
            var sum = 0.0;
            foreach (var id in ids)
            {
                sum += MiddleOf(id, x, cardWidth);
            }

            return ids.Count == 0 ? null : sum / ids.Count;
        }

        /// <summary>The width of the tree, how far all children are to the side of their parents, and whether siblings changed sides.</summary>
        private double Cost(List<List<List<int>>> rows, Dictionary<int, double> x) => x.Values.Max() - x.Values.Min()
            + links.Above.Sum(l => Center(l.Value, x) is double parents ? Math.Abs(parents - x[l.Key] - Width(l.Key) / 2) : 0)
            + (siblings?.Count(rows, x).Turned ?? 0) * TurnedSiblings * cardWidth;

        /// <summary>
        /// Sorts the clusters of a row by their desired center (keeping the current place where there is none)
        /// and places them as close to these centers as possible without overlapping. Clusters in each other's way
        /// give way to both sides: pushed to the right only, the tree would get wider with each pass.
        /// With <paramref name="keepOrder"/> they are not sorted. If there are <paramref name="bounds"/>, all of them stay between these.
        /// </summary>
        private void Place(List<List<int>> row, Dictionary<int, double> x, Func<List<int>, double?> desiredCenter, bool keepOrder = false,
            (double Left, double Right)? bounds = null)
        {
            // Those without a wish hardly count, so that they make room for the others.
            const double NoWish = .01;
            sorted.Clear();
            for (var i = 0; i < row.Count; i++)
            {
                var wish = desiredCenter(row[i]);
                sorted.Add((row[i], wish ?? (row[i].TrueForAll(x.ContainsKey) ? Center(row[i], x) : null), wish is null ? NoWish : 1, i));
            }

            if (!keepOrder)
            {
                sorted.Sort(static (a, b) => (a.Center ?? double.MaxValue).CompareTo(b.Center ?? double.MaxValue) is var order and not 0 ? order : a.Index.CompareTo(b.Index));
                for (var i = 0; i < sorted.Count; i++)
                {
                    row[i] = sorted[i].Cluster;
                }
            }

            // Side by side without spare room, each cluster starts at its offset. How far it is moved from there must not get smaller from left to right,
            // or they overlap: neighbours for whom it would are joined into a block, moved by the average of what they want.
            offsets.Clear();
            blocks.Clear();
            var offset = 0.0;
            for (var i = 0; i < sorted.Count; i++)
            {
                var (cluster, center, weight, _) = sorted[i];
                var width = WidthOf(cluster);
                var block = (Shift: center is double c ? c - width / 2 - offset : blocks.Count > 0 ? blocks[^1].Shift : 0, Weight: weight, Count: 1);
                while (blocks.Count > 0 && blocks[^1].Shift >= block.Shift)
                {
                    var left = blocks[^1];
                    blocks.RemoveAt(blocks.Count - 1);
                    var sum = left.Weight + block.Weight;
                    block = ((left.Shift * left.Weight + block.Shift * block.Weight) / sum, sum, left.Count + block.Count);
                }

                blocks.Add(block);
                offsets.Add(offset);
                offset += width + (i + 1 < sorted.Count ? Gap(cluster, sorted[i + 1].Cluster) : 0);
            }

            // Limited alike, the shifts still do not get smaller from left to right.
            var next = 0;
            foreach (var block in blocks)
            {
                var shift = bounds is var (left, right) ? Math.Clamp(block.Shift, left, Math.Max(left, right - offset)) : block.Shift;
                for (var last = next + block.Count; next < last; next++)
                {
                    var cluster = row[next];
                    for (var i = 0; i < cluster.Count; i++)
                    {
                        x[cluster[i]] = offsets[next] + shift + i * (cardWidth + HorizontalGap);
                    }
                }
            }
        }
    }
}
