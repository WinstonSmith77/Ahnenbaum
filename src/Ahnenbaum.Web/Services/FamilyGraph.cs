using System.Globalization;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>A person placed on the family graph. X and Y are the top-left corner in pixels.</summary>
public record GraphCard(Person Person, int Generation, double X, double Y);

/// <summary>A line of the family graph as an SVG path.</summary>
public record GraphLine(string Path, bool IsSpouse, bool Dashed);

/// <summary>The marriage rings drawn on a spouse line; X and Y are their centre. <paramref name="SideBySide"/>: in the gap between two neighbouring cards.</summary>
public record GraphRing(Marriage Marriage, double X, double Y, bool SideBySide);

public record FamilyGraphLayout(
    IReadOnlyList<GraphCard> Cards, IReadOnlyList<GraphLine> Lines, IReadOnlyList<GraphRing> Rings, double Width, double Height,
    double CardWidth)
{
    public static readonly FamilyGraphLayout Empty = new([], [], [], 0, 0, FamilyGraph.CardWidth);
}

/// <summary>
/// Lays out everyone connected to a person through parents, children and marriages:
/// one row per generation (oldest at the top), couples side by side, children below their parents.
/// </summary>
public static class FamilyGraph
{
    /// <summary>The usual width of the cards; wider when the names need it, see <see cref="CardWidthFor"/>.</summary>
    public const double CardWidth = 170;

    /// <summary>The widest the cards get for long names; longer ones are cut off with "…".</summary>
    public const double MaxCardWidth = 352;
    /// <summary>Room for five lines: the short name, all first names, the birth name, birth and death.</summary>
    public const double CardHeight = 98;
    /// <summary>Wide enough for the rings and the jubilee badge between a couple.</summary>
    public const double HorizontalGap = 48;
    public const double VerticalGap = 72;
    private const double Margin = 16;
    private const int Sweeps = 4;
    /// <summary>How often the rows are moved together in the end; more hardly changes anything.</summary>
    private const int SettlingSweeps = 10;
    /// <summary>How many starting orders are tried for a usual family; fewer for a very large one, see <see cref="PeopleArranged"/>.</summary>
    private const int MostTries = 24;
    /// <summary>About how many cards are arranged in all tries together, so that a very large family does not take long.</summary>
    private const int PeopleArranged = 4000;

    /// <summary>
    /// A card width for all cards in which the longest of the bold names and of the smaller texts below them fits, between <see cref="CardWidth"/> and <see cref="MaxCardWidth"/>.
    /// The width of the text is estimated from its letters, as the server cannot measure it; WithPhoto tells which cards have a miniature.
    /// </summary>
    public static double CardWidthFor(IEnumerable<(string Name, bool WithPhoto)> names, IEnumerable<(string Text, bool WithPhoto)>? smallTexts = null)
    {
        // The bold name is 0.9rem (14.4 px); its letters are about 0.6 of that wide, narrow ones less, wide ones more.
        static double TextWidth(string text) => text.Sum(c => c switch
        {
            'i' or 'j' or 'l' or 'I' or '.' or ',' or '\'' or ' ' or 'f' or 't' or 'r' => 5.0,
            'm' or 'w' or 'M' or 'W' => 13.5,
            _ when char.IsUpper(c) => 10.5,
            _ => 8.6,
        });

        // Padding and border of the card, and the miniature with its gap.
        const double Frame = 26;
        const double Photo = 64 + 7;
        // The other lines are up to 0.85rem and not bold.
        const double Small = .87;
        var needed = names.Select(n => (Width: TextWidth(n.Name), n.WithPhoto))
            .Concat((smallTexts ?? []).Select(t => (Width: TextWidth(t.Text) * Small, t.WithPhoto)))
            .Select(t => t.Width + Frame + (t.WithPhoto ? Photo : 0)).DefaultIfEmpty(0).Max();
        return Math.Clamp(Math.Ceiling(needed), CardWidth, MaxCardWidth);
    }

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

    /// <summary>The person and their ancestors: parents, grandparents and so on, without siblings, other spouses or descendants.</summary>
    public static List<Person> OnlyAncestors(IReadOnlyCollection<Person> people, int rootId)
    {
        var byId = people.ToDictionary(p => p.Id);
        if (!byId.ContainsKey(rootId))
        {
            return [];
        }

        var shown = AncestorsOf(rootId, byId);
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

    /// <param name="people">Those who may be shown.</param>
    /// <param name="marriages">All marriages; those of people not shown are left out.</param>
    /// <param name="rootId">The person in the middle; only those connected to them are placed.</param>
    /// <param name="cardWidth">The width of all cards, see <see cref="CardWidthFor"/>.</param>
    /// <param name="roundness">How round the lines are: from 0 (right angles) over 1 (curves) to 2 (the softest curves). The cards stay where they are.</param>
    public static FamilyGraphLayout Build(IReadOnlyCollection<Person> people, IReadOnlyCollection<Marriage> marriages, int rootId,
        double cardWidth = CardWidth, double roundness = 1)
    {
        var generations = Connected(people, marriages, rootId);
        if (generations.Count == 0)
        {
            return FamilyGraphLayout.Empty;
        }

        var byId = people.Where(p => generations.ContainsKey(p.Id)).ToDictionary(p => p.Id);
        var children = ChildrenOf(byId.Values, byId);
        var shown = marriages.Where(m => byId.ContainsKey(m.Person1Id) && byId.ContainsKey(m.Person2Id)).ToList();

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
        var order = generations.Keys.ToList();
        var rows = order
            .GroupBy(id => generations[id])
            .OrderBy(g => g.Key)
            .Select(g => Clusters(g.ToList(), partners, byId))
            .ToList();

        // Where the families end up depends on the order they start in. So several are tried, always the same ones, and the one with the shortest lines and the least width is taken.
        var x = Arrange(rows);
        var tries = Math.Clamp(PeopleArranged / byId.Count, 1, MostTries);
        var (start, best) = (rows, Cost(x));
        for (var attempt = 1; attempt < tries; attempt++)
        {
            var otherRows = start.Select((row, r) => Shuffled(row, attempt * 31 + r)).ToList();
            var otherX = Arrange(otherRows);
            var cost = Cost(otherX);
            // Clearly better, not just by rounding.
            if (cost < best - 1)
            {
                (rows, x, best) = (otherRows, otherX, cost);
            }
        }

        var minX = x.Values.Min();
        var rowOf = rows.SelectMany((row, r) => row.SelectMany(c => c).Select(id => (id, r))).ToDictionary(t => t.id, t => t.r);
        var position = rows.SelectMany(row => row.SelectMany(c => c).Select((id, i) => (id, i))).ToDictionary(t => t.id, t => t.i);

        // An arc above the first row, with its rings, needs room there.
        var top = shown.Any(m => rowOf[m.Person1Id] == 0 && rowOf[m.Person2Id] == 0 && !Adjacent(m.Person1Id, m.Person2Id)) ? Margin + 20 : Margin;
        var cards = new List<GraphCard>();
        var y = new Dictionary<int, double>();
        for (var r = 0; r < rows.Count; r++)
        {
            foreach (var id in rows[r].SelectMany(c => c))
            {
                x[id] = x[id] - minX + Margin;
                y[id] = top + r * (CardHeight + VerticalGap);
                cards.Add(new GraphCard(byId[id], generations[id], x[id], y[id]));
            }
        }

        var lines = new List<GraphLine>();

        var rings = new List<GraphRing>();
        foreach (var m in shown)
        {
            var (path, ringX, ringY) = SpousePath(m.Person1Id, m.Person2Id);
            lines.Add(new GraphLine(path, true, m.Divorced));
            rings.Add(new GraphRing(m, ringX, ringY, Adjacent(m.Person1Id, m.Person2Id)));
        }

        // Children drawn as a family: below their parents' row, from the middle of the couple (or the single parent).
        var families = new Dictionary<string, (double StartX, double StartY, int Row, List<int> Children)>();
        foreach (var child in byId.Values)
        {
            var parents = child.ParentIds.Where(byId.ContainsKey).Distinct().Order().ToList();
            if (parents.Count == 0)
            {
                continue;
            }

            var aboveChild = parents.All(p => rowOf[p] == rowOf[child.Id] - 1);
            if (aboveChild && (parents.Count == 1 || Adjacent(parents[0], parents[1])))
            {
                var key = string.Join(',', parents);
                if (!families.TryGetValue(key, out var family))
                {
                    family = (parents.Average(p => x[p] + cardWidth / 2),
                        parents.Count == 2 ? y[parents[0]] + CardHeight / 2 : y[parents[0]] + CardHeight,
                        rowOf[child.Id], []);
                    families[key] = family;
                }
                family.Children.Add(child.Id);
            }
            else
            {
                var childCenter = x[child.Id] + cardWidth / 2;
                foreach (var p in parents)
                {
                    lines.Add(new GraphLine(
                        $"M {N(x[p] + cardWidth / 2)} {N(y[p] + CardHeight)} {Curve(x[p] + cardWidth / 2, y[p] + CardHeight, childCenter, y[child.Id], roundness)}", false, false));
                }
            }
        }

        foreach (var row in families.Values.GroupBy(f => f.Row))
        {
            // Families whose curves would overlap bend at different heights (lanes) in the gap between the rows.
            var spans = row
                .Select(f =>
                {
                    var centers = f.Children.Select(c => x[c] + cardWidth / 2).Append(f.StartX).ToList();
                    return (Family: f, From: centers.Min(), To: centers.Max());
                })
                .OrderBy(s => s.From)
                .ToList();
            var laneEnds = new List<double>();
            var lanes = new List<int>();
            foreach (var span in spans)
            {
                var lane = laneEnds.FindIndex(end => end < span.From - 4);
                if (lane < 0)
                {
                    lane = laneEnds.Count;
                    laneEnds.Add(span.To);
                }
                else
                {
                    laneEnds[lane] = span.To;
                }

                lanes.Add(lane);
            }

            var spacing = Math.Min(10, (VerticalGap - 24) / Math.Max(1, laneEnds.Count - 1));
            for (var i = 0; i < spans.Count; i++)
            {
                var (family, _, _) = spans[i];
                var childTop = y[family.Children[0]];
                var middleY = childTop - VerticalGap / 2 + (lanes[i] - (laneEnds.Count - 1) / 2.0) * spacing;
                foreach (var c in family.Children)
                {
                    // Straight down between the couple, and curved only in the gap below, so that no card is crossed.
                    lines.Add(new GraphLine(
                        $"M {N(family.StartX)} {N(family.StartY)} {Bend(family.StartX, childTop - VerticalGap, x[c] + cardWidth / 2, childTop, middleY, roundness)}", false, false));
                }
            }
        }

        var width = cards.Max(c => c.X) + cardWidth + Margin;
        var height = cards.Max(c => c.Y) + CardHeight + Margin;
        return new FamilyGraphLayout(cards, lines, rings, width, height, cardWidth);

        // Orders the rows (in place) and gives everyone their left edge.
        Dictionary<int, double> Arrange(List<List<List<int>>> rows)
        {
            var x = new Dictionary<int, double>();
            foreach (var row in rows)
            {
                Place(row, x, _ => null, cardWidth);
            }

            // Barycenter heuristic: move each family below its parents and above its children, a few times in both directions.
            for (var sweep = 0; sweep < Sweeps; sweep++)
            {
                for (var r = rows.Count - 2; r >= 0; r--)
                {
                    Place(rows[r], x, ChildrenCenter, cardWidth);
                }

                for (var r = 1; r < rows.Count; r++)
                {
                    foreach (var cluster in rows[r])
                    {
                        if (cluster.Count > 1 && ParentsCenter([cluster[0]]) > ParentsCenter([cluster[^1]]))
                        {
                            cluster.Reverse();
                        }
                    }

                    Place(rows[r], x, ParentsCenter, cardWidth);
                }
            }

            // So far each row only followed the one above it. Now that the order is found, each family moves between its parents and its children, which closes gaps.
            for (var sweep = 0; sweep < SettlingSweeps; sweep++)
            {
                foreach (var row in rows.AsEnumerable().Reverse().Concat(rows))
                {
                    Place(row, x, RelativesCenter, cardWidth, keepOrder: true);
                }
            }

            return x;

            // The middle of the cards, not their left edges: otherwise each pass moves the families sideways, away from those without such relatives.
            double? ParentsCenter(List<int> cluster) => Average(cluster.SelectMany(id =>
                byId[id].ParentIds.Where(x.ContainsKey).Select(p => x[p] + cardWidth / 2)));
            double? ChildrenCenter(List<int> cluster) => Average(cluster.SelectMany(id => children[id]).Distinct().Select(c => x[c] + cardWidth / 2));
            double? RelativesCenter(List<int> cluster) => Average(new[] { ParentsCenter(cluster), ChildrenCenter(cluster) }.OfType<double>());
        }

        // The width of the tree and how far all children are to the side of their parents.
        double Cost(Dictionary<int, double> x) => x.Values.Max() - x.Values.Min()
            + byId.Values.Sum(p => Average(p.ParentIds.Where(x.ContainsKey).Select(id => x[id])) is double parents ? Math.Abs(parents - x[p.Id]) : 0);

        bool Adjacent(int a, int b) => rowOf[a] == rowOf[b] && Math.Abs(position[a] - position[b]) == 1;

        // The path of a spouse line, and the middle of it, where the rings go.
        (string Path, double MiddleX, double MiddleY) SpousePath(int a, int b)
        {
            if (x[a] > x[b])
            {
                (a, b) = (b, a);
            }

            var middle = y[a] + CardHeight / 2;
            if (Adjacent(a, b))
            {
                return ($"M {N(x[a] + cardWidth)} {N(middle)} H {N(x[b])}", (x[a] + cardWidth + x[b]) / 2, middle);
            }

            var (centerA, centerB) = (x[a] + cardWidth / 2, x[b] + cardWidth / 2);
            if (rowOf[a] == rowOf[b])
            {
                // Not next to each other: an arc above the cards in between, its highest point 3/4 of the way up.
                var cardTop = y[a];
                return ($"M {N(centerA)} {N(cardTop)} C {N(centerA)} {N(cardTop - 28)} {N(centerB)} {N(cardTop - 28)} {N(centerB)} {N(cardTop)}",
                    (centerA + centerB) / 2, cardTop - 21);
            }
            var (middleA, middleB) = (y[a] + CardHeight / 2, y[b] + CardHeight / 2);
            return ($"M {N(centerA)} {N(middleA)} {Curve(centerA, middleA, centerB, middleB, roundness)}", (centerA + centerB) / 2, (middleA + middleB) / 2);
        }
    }

    /// <summary>
    /// Sorts the clusters of a row by their desired center (keeping the current place where there is none)
    /// and places them as close to these centers as possible without overlapping. Clusters in each other's way
    /// give way to both sides: pushed to the right only, the tree would get wider with each pass.
    /// With <paramref name="keepOrder"/> they are not sorted.
    /// </summary>
    private static void Place(List<List<int>> row, Dictionary<int, double> x, Func<List<int>, double?> desiredCenter, double cardWidth,
        bool keepOrder = false)
    {
        // Those without a wish hardly count, so that they make room for the others.
        const double NoWish = .01;
        var sorted = row
            .Select((cluster, i) =>
            {
                var wish = desiredCenter(cluster);
                var current = cluster.All(x.ContainsKey) ? cluster.Average(id => x[id]) + cardWidth / 2 : (double?)null;
                return (Cluster: cluster, Center: wish ?? current, Weight: wish is null ? NoWish : 1, Index: i);
            })
            .OrderBy(t => keepOrder ? 0 : t.Center ?? double.MaxValue)
            .ThenBy(t => t.Index)
            .ToList();
        row.Clear();
        row.AddRange(sorted.Select(t => t.Cluster));

        // Side by side without spare room, each cluster starts at its offset. How far it is moved from there must not get smaller from left to right,
        // or they overlap: neighbours for whom it would are joined into a block, moved by the average of what they want.
        var offsets = new List<double>();
        var blocks = new List<(double Shift, double Weight, int Count)>();
        var offset = 0.0;
        foreach (var (cluster, center, weight, _) in sorted)
        {
            var width = cluster.Count * cardWidth + (cluster.Count - 1) * HorizontalGap;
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
            offset += width + HorizontalGap;
        }

        var shifts = blocks.SelectMany(b => Enumerable.Repeat(b.Shift, b.Count));
        foreach (var ((cluster, start), shift) in row.Zip(offsets).Zip(shifts))
        {
            for (var i = 0; i < cluster.Count; i++)
            {
                x[cluster[i]] = start + shift + i * (cardWidth + HorizontalGap);
            }
        }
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

    private static ILookup<int, int> ChildrenOf(IEnumerable<Person> people, Dictionary<int, Person> byId) => people
        .SelectMany(p => p.ParentIds.Where(byId.ContainsKey).Distinct(), (p, parent) => (Parent: parent, Child: p.Id))
        .ToLookup(x => x.Parent, x => x.Child);

    private static ILookup<int, int> SpousesOf(IEnumerable<Marriage> marriages, Dictionary<int, Person> byId) => marriages
        .Where(m => byId.ContainsKey(m.Person1Id) && byId.ContainsKey(m.Person2Id))
        .SelectMany(m => new[] { (m.Person1Id, m.Person2Id), (m.Person2Id, m.Person1Id) })
        .ToLookup(x => x.Item1, x => x.Item2);

    private static double? Average(IEnumerable<double> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : list.Average();
    }

    /// <summary>
    /// How much of a line stays straight at its ends, so that it stands upright on the card. The softest curves need all the room between the rows
    /// and bend from the start, but still leave and arrive vertically.
    /// </summary>
    private static double Upright(double roundness) => 8 * Math.Clamp(2 - roundness, 0, 1);

    /// <summary>
    /// Where the control points of half an S-shaped curve are, as parts of its width and height: <c>End</c> below the upright end, <c>Across</c> and <c>Down</c>
    /// before the middle. These bend the least (largest smallest radius), found by trying out many for lines of different widths.
    /// </summary>
    private static (double End, double Across, double Down) Softest(double width, double height)
    {
        var ratio = height == 0 ? 0 : Math.Abs(width / height);
        return (.3, .6 + .3 * ratio / (ratio + 1), .3 * Math.Clamp(2 - ratio, 0, 1));
    }

    /// <summary>
    /// From the current point at (<paramref name="fromX"/>, <paramref name="fromY"/>) down, across at <paramref name="middleY"/> and down to a card.
    /// Without <paramref name="roundness"/> the two corners are right angles. First they become round corners that grow until they meet in the middle,
    /// then the line tilts there and gets softer. Neither its direction nor its curvature (the first and second derivative) ever jumps, see <see cref="Half"/>.
    /// </summary>
    private static string Bend(double fromX, double fromY, double toX, double toY, double middleY, double roundness)
    {
        if (roundness <= 0)
        {
            return $"V {N(middleY)} H {N(toX)} V {N(toY)}";
        }

        // From this roundness on the corners meet, and the middle tilts.
        const double Meet = .6;
        // The control points of a round corner.
        const double Corner = .6;
        var size = Math.Min(1, roundness / Meet);
        var soft = Math.Clamp((roundness - Meet) / (2 - Meet), 0, 1);
        var upright = Upright(roundness);

        var across = (toX - fromX) / 2 * size;
        var above = (middleY - fromY - upright) * size;
        var below = (toY - upright - middleY) * size;
        var softest = Softest(across, Math.Min(above, below));
        var end = Corner + (softest.End - Corner) * soft;
        // The same for both halves, as they meet there.
        var handle = (X: across * (Corner + (softest.Across - Corner) * soft), Y: Math.Min(above, below) * softest.Down * Math.Min(1, 2 * soft));
        return $"V {N(middleY - above)}"
            + Half((fromX, middleY - above), above * end, (fromX + across, middleY), handle, toMiddle: true)
            + $" H {N(toX - across)}"
            + Half((toX, middleY + below), -below * end, (toX - across, middleY), (-handle.X, -handle.Y), toMiddle: false)
            + $" V {N(toY)}";
    }

    /// <summary>
    /// The line to someone who is not right below or beside: straight to them without <paramref name="roundness"/>,
    /// else an S-shaped curve from the current point at (<paramref name="fromX"/>, <paramref name="fromY"/>) with upright ends, as smooth as <see cref="Bend"/>.
    /// </summary>
    private static string Curve(double fromX, double fromY, double toX, double toY, double roundness)
    {
        if (roundness <= 0)
        {
            return $"L {N(toX)} {N(toY)}";
        }

        var round = Math.Min(1, roundness);
        var upright = Upright(roundness) * round * Math.Sign(toY - fromY);
        var (start, end) = (fromY + upright, toY - upright);
        var middle = (X: (fromX + toX) / 2, Y: (start + end) / 2);
        var (width, height) = (middle.X - fromX, middle.Y - start);
        // Hardly round, the middle follows the straight line, and the ends turn into it quickly.
        // It always slants, so that it crosses the level lines of other families instead of lying on them.
        const double Slant = .2;
        const double End = .55;
        var handle = (X: width * .5, Y: height * (.5 + (Slant - .5) * round));
        var down = height * End * round;
        return $"V {N(start)}"
            + Half((fromX, start), down, middle, handle, toMiddle: true)
            + Half((toX, end), -down, middle, (-handle.X, -handle.Y), toMiddle: false)
            + $" V {N(toY)}";
    }

    /// <summary>
    /// Half an S-shaped curve, or a round corner, between an upright <paramref name="end"/> and the <paramref name="middle"/>; <paramref name="down"/> and
    /// <paramref name="handle"/> lead from the one and to the other. It is a uniform cubic B-spline, whose first and second derivative are continuous by nature.
    /// At both ends three of its control points are in line at the same distance: it passes through the one between them without curvature,
    /// so that a straight piece or the other half can follow.
    /// </summary>
    private static string Half((double X, double Y) end, double down, (double X, double Y) middle, (double X, double Y) handle, bool toMiddle)
    {
        (double X, double Y)[] points =
        [
            (end.X, end.Y - down), end, (end.X, end.Y + down),
            (middle.X - handle.X, middle.Y - handle.Y), middle, (middle.X + handle.X, middle.Y + handle.Y),
        ];
        if (!toMiddle)
        {
            Array.Reverse(points);
        }

        // Each four points in a row make a part, written as the Bézier curve of the same shape.
        var path = "";
        for (var i = 1; i < points.Length - 2; i++)
        {
            var (b, c, d) = (points[i], points[i + 1], points[i + 2]);
            path += $" C {N((2 * b.X + c.X) / 3)} {N((2 * b.Y + c.Y) / 3)} {N((b.X + 2 * c.X) / 3)} {N((b.Y + 2 * c.Y) / 3)}"
                + $" {N((b.X + 4 * c.X + d.X) / 6)} {N((b.Y + 4 * c.Y + d.Y) / 6)}";
        }

        return path;
    }

    // Exact enough that rounding does not bend the short parts of a curve.
    private static string N(double value) => value.ToString("0.#####", CultureInfo.InvariantCulture);
}
