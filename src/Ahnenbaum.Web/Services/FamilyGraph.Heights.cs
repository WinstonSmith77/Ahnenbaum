using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// The extra compact tree: the cards keep their places from left to right and who is above whom, but not their rows. Each family moves up or down
/// until it meets another card or line, so that people who have nothing to do with each other need only a small gap between them.
/// </summary>
public static partial class FamilyGraph
{
    /// <summary>The room between two cards below each other, if no line has to pass between them.</summary>
    private const double StackGap = 26;

    /// <summary>The room for the lines of one family above the children; where the lines of several families cross it is <see cref="VerticalGap"/>.</summary>
    private const double LineRoom = 54;

    /// <summary>
    /// The lines of a family from one row to a lower one: from the middle of the couple, the single parent or a trunk to the children there, and to the next trunk.
    /// </summary>
    private sealed record FamilyPart(string Key, int Row, List<int> Parents, double StartX, List<int> Ends);

    /// <summary>The top edges of all cards, and the room between top and bottom for each <see cref="FamilyPart"/>.</summary>
    private sealed record Heights(Dictionary<int, double> Y, Dictionary<(string Key, int Row), (double Top, double Bottom)> Rooms);

    /// <summary>A couple or single card, or the lines of families that overlap, with the room it needs from left to right.</summary>
    private sealed class Block(double left, double right, double height, bool isLines)
    {
        public double Left { get; set; } = left;
        public double Right { get; set; } = right;
        public double Height { get; } = height;
        public bool IsLines { get; } = isLines;
        public double Top { get; set; }
        public List<int> Ids { get; init; } = [];
        public List<FamilyPart> Parts { get; init; } = [];

        /// <summary>How far above the cards of the block it starts: room for the arc between spouses who are not side by side.</summary>
        public double Above { get; init; }
    }

    private static double MiddleOf(int id, Dictionary<int, double> x, double cardWidth) => x[id] + (IsTrunk(id) ? 0 : cardWidth / 2);

    /// <summary>Where each card is: its row and the position in it.</summary>
    private static Dictionary<int, (int Row, int Position)> PlacesIn(List<List<List<int>>> rows) =>
        rows.SelectMany((row, r) => row.SelectMany(cluster => cluster).Select((id, i) => (id, Place: (Row: r, Position: i)))).ToDictionary(t => t.id, t => t.Place);

    /// <summary>
    /// The lines of all children who are below their parents, if these are side by side, by family and row.
    /// The others are <c>Loose</c>: each parent has a line of their own to them, wherever they are.
    /// </summary>
    private static (List<FamilyPart> Parts, List<(Person Child, List<int> Parents)> Loose) FamilyParts(Dictionary<int, Person> byId,
        Dictionary<int, (int Row, int Position)> places, Dictionary<string, List<int>> trunks, Dictionary<int, double> x, double cardWidth)
    {
        var parts = new Dictionary<(string Key, int Row), FamilyPart>();
        var loose = new List<(Person, List<int>)>();
        foreach (var child in byId.Values)
        {
            var parents = ParentsOf(child, byId);
            if (parents.Count == 0)
            {
                continue;
            }

            var key = FamilyKey(parents);
            var trunk = trunks.GetValueOrDefault(key, []);
            var (row, position) = places[parents[0]];
            var rowsBelow = places[child.Id].Row - row;
            var together = parents.Count == 1 || (places[parents[1]].Row == row && Math.Abs(places[parents[1]].Position - position) == 1);
            if (rowsBelow < 1 || rowsBelow > trunk.Count + 1 || !together)
            {
                loose.Add((child, parents));
                continue;
            }

            if (!parts.ContainsKey((key, row + 1)))
            {
                var part = new FamilyPart(key, row + 1, parents, parents.Average(p => MiddleOf(p, x, cardWidth)), []);
                parts[(key, part.Row)] = part;
                foreach (var id in trunk)
                {
                    part.Ends.Add(id);
                    part = new FamilyPart(key, part.Row + 1, parents, x[id], []);
                    parts[(key, part.Row)] = part;
                }
            }

            parts[(key, places[child.Id].Row)].Ends.Add(child.Id);
        }

        return ([.. parts.Values], loose);
    }

    /// <summary>
    /// Moves everything as far up as it can go, and then those without parents down to their children. What was above something else in the rows stays above it
    /// wherever they overlap from left to right, and all lines run in the room of their family or straight down from it: so none of them crosses a card.
    /// </summary>
    private static Heights HeightsOf(Dictionary<int, Person> byId, List<Marriage> shown, Tree tree, double cardWidth)
    {
        // This close to each other two cards count as overlapping.
        const double Side = 8;
        const double Arc = 34;
        var (rows, x, links, _) = tree;
        var places = PlacesIn(rows);
        var (parts, loose) = FamilyParts(byId, places, links.Trunks, x, cardWidth);
        var arcs = shown.Where(m => places[m.Person1Id].Row == places[m.Person2Id].Row && Math.Abs(places[m.Person1Id].Position - places[m.Person2Id].Position) != 1)
            .SelectMany(m => new[] { m.Person1Id, m.Person2Id }).ToHashSet();
        var partsOfRow = parts.ToLookup(p => p.Row);

        // From top to bottom, as in the rows.
        var blocks = new List<Block>();
        for (var r = 0; r < rows.Count; r++)
        {
            // Lines that overlap share their room, as in the gap between two rows.
            Block? open = null;
            foreach (var (part, left, right) in partsOfRow[r].Select(p =>
            {
                var middles = p.Ends.Select(id => MiddleOf(id, x, cardWidth)).Append(p.StartX).ToList();
                return (p, Left: middles.Min() - Side, Right: middles.Max() + Side);
            }).OrderBy(p => p.Left).ToList())
            {
                if (open is not null && left < open.Right)
                {
                    var joined = new Block(open.Left, Math.Max(open.Right, right), VerticalGap, isLines: true) { Parts = [.. open.Parts, part] };
                    blocks[^1] = open = joined;
                }
                else
                {
                    blocks.Add(open = new Block(left, right, LineRoom, isLines: true) { Parts = [part] });
                }
            }

            foreach (var cluster in rows[r].Where(c => !IsTrunk(c[0])))
            {
                var above = cluster.Exists(arcs.Contains) ? Arc : 0;
                blocks.Add(new Block(cluster.Min(id => x[id]) - Side, cluster.Max(id => x[id]) + cardWidth + Side, CardHeight + above, isLines: false) { Ids = cluster, Above = above });
            }
        }

        var blockOf = blocks.SelectMany((b, i) => b.Ids.Select(id => (id, i))).ToDictionary(t => t.id, t => t.i);
        // Children with a line of their own from each parent stay below them too, although nothing else keeps them there.
        var below = loose.SelectMany(l => l.Parents.Select(p => (Parent: blockOf[p], Child: blockOf[l.Child.Id]))).Where(l => l.Parent < l.Child).ToHashSet();

        double? Gap(int upper, int lower)
        {
            var (a, b) = (blocks[upper], blocks[lower]);
            var overlap = a.Left < b.Right && b.Left < a.Right;
            return below.Contains((upper, lower)) ? VerticalGap : !overlap ? null : a.IsLines || b.IsLines ? 0 : StackGap;
        }

        for (var i = 0; i < blocks.Count; i++)
        {
            blocks[i].Top = Enumerable.Range(0, i).Max(j => Gap(j, i) is double gap ? blocks[j].Top + blocks[j].Height + gap : (double?)null) ?? 0;
        }

        for (var i = blocks.Count - 1; i >= 0; i--)
        {
            // Lines are close to the children, and so are the oldest of each family.
            if (!blocks[i].IsLines && blocks[i].Ids.Exists(id => links.Above[id].Count > 0))
            {
                continue;
            }

            if (Enumerable.Range(i + 1, blocks.Count - i - 1).Min(j => Gap(i, j) is double gap ? blocks[j].Top - blocks[i].Height - gap : (double?)null) is double lowest
                && (blocks[i].IsLines || blocks[i].Ids.Exists(id => links.Below[id].Any())))
            {
                blocks[i].Top = lowest;
            }
        }

        var first = blocks.Min(b => b.Top);
        return new Heights(
            blocks.SelectMany(b => b.Ids.Select(id => (id, Y: b.Top - first + b.Above))).ToDictionary(t => t.id, t => t.Y),
            blocks.SelectMany(b => b.Parts.Select(p => (Key: (p.Key, p.Row), Room: (b.Top - first, b.Top - first + b.Height)))).ToDictionary(t => t.Key, t => t.Room));
    }
}
