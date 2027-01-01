using System.Globalization;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>The lines between the cards.</summary>
public static partial class FamilyGraph
{
    /// <summary>Draws the lines between cards whose places are known: the row and the position in it from the start, the pixels by <see cref="Place"/>.</summary>
    private sealed class Drawing(Dictionary<int, Person> byId, Dictionary<int, (int Row, int Position)> places,
        Dictionary<string, List<int>> trunks, Dictionary<(string Key, int Row), (double Top, double Bottom)>? rooms, double cardWidth, double roundness)
    {
        // The top-left corners of the cards.
        private readonly Dictionary<int, double> x = [];
        private readonly Dictionary<int, double> y = [];

        public void Place(int id, double left, double top) => (x[id], y[id]) = (left, top);

        /// <summary>Whether the two cards are next to each other in the same row.</summary>
        public bool Adjacent(int a, int b) => places[a].Row == places[b].Row && Math.Abs(places[a].Position - places[b].Position) == 1;

        /// <summary>The path of a spouse line, and the middle of it, where the rings go.</summary>
        public (string Path, double MiddleX, double MiddleY) SpousePath(int a, int b)
        {
            if (x[a] > x[b])
            {
                (a, b) = (b, a);
            }

            var middle = y[a] + CardHeight / 2;
            if (Adjacent(a, b) && y[a] != y[b])
            {
                // In the ultracompact tree neighbours can have different heights, if they are of different generations.
                var (right, left, other) = (x[a] + cardWidth, x[b], y[b] + CardHeight / 2);
                var between = (right + left) / 2;
                return ($"M {N(right)} {N(middle)} C {N(between)} {N(middle)} {N(between)} {N(other)} {N(left)} {N(other)}", between, (middle + other) / 2);
            }

            if (Adjacent(a, b))
            {
                return ($"M {N(x[a] + cardWidth)} {N(middle)} H {N(x[b])}", (x[a] + cardWidth + x[b]) / 2, middle);
            }

            var (centerA, centerB) = (x[a] + cardWidth / 2, x[b] + cardWidth / 2);
            if (places[a].Row == places[b].Row)
            {
                // Not next to each other: an arc above the cards in between, its highest point 3/4 of the way up.
                var cardTop = y[a];
                return ($"M {N(centerA)} {N(cardTop)} C {N(centerA)} {N(cardTop - 28)} {N(centerB)} {N(cardTop - 28)} {N(centerB)} {N(cardTop)}",
                    (centerA + centerB) / 2, cardTop - 21);
            }
            var (middleA, middleB) = (y[a] + CardHeight / 2, y[b] + CardHeight / 2);
            return ($"M {N(centerA)} {N(middleA)} {Curve(centerA, middleA, centerB, middleB, roundness)}", (centerA + centerB) / 2, (middleA + middleB) / 2);
        }

        /// <summary>The lines from all parents to their children, and between parents side by side who are not among the <paramref name="marriages"/>.</summary>
        public List<GraphLine> ChildLines(IEnumerable<Marriage> marriages)
        {
            var lines = new List<GraphLine>();
            var married = marriages.SelectMany(m => new[] { (m.Person1Id, m.Person2Id), (m.Person2Id, m.Person1Id) }).ToHashSet();

            // Children drawn as a family: below their parents, from the middle of the couple (or the single parent). In the compact tree the line may
            // go on to further rows, through the trunks of the family: then there is a part for each gap between two rows.
            var (parts, loose) = FamilyParts(byId, places, trunks, x, cardWidth);
            foreach (var (child, parents) in loose)
            {
                var childCenter = x[child.Id] + cardWidth / 2;
                foreach (var p in parents)
                {
                    lines.Add(new GraphLine(
                        $"M {N(x[p] + cardWidth / 2)} {N(y[p] + CardHeight)} {Curve(x[p] + cardWidth / 2, y[p] + CardHeight, childCenter, y[child.Id], roundness)}", false, false));
                }
            }

            // Where the lines bend: usually in the whole gap above the row they lead to.
            (double Top, double Bottom) RoomOf(string key, int row, List<int> parents)
            {
                if (rooms is not null)
                {
                    return rooms[(key, row)];
                }

                var top = y[parents[0]] + CardHeight + (row - 1 - places[parents[0]].Row) * (CardHeight + VerticalGap);
                return (top, top + VerticalGap);
            }

            var families = new List<(double StartX, double StartY, int Row, double Top, double Bottom, List<(double X, double Y)> Ends)>();
            foreach (var part in parts)
            {
                var (top, bottom) = RoomOf(part.Key, part.Row, part.Parents);
                var first = part.Row == places[part.Parents[0]].Row + 1;
                if (first && part.Parents.Count == 2 && !married.Contains((part.Parents[0], part.Parents[1])))
                {
                    // The line to the children would start in the empty gap between them.
                    lines.Add(new GraphLine(SpousePath(part.Parents[0], part.Parents[1]).Path, false, false));
                }

                // The next part goes on where the one above it ends.
                var startY = !first ? RoomOf(part.Key, part.Row - 1, part.Parents).Bottom : part.Parents.Average(p => y[p]) + (part.Parents.Count == 2 ? CardHeight / 2 : CardHeight);
                families.Add((part.StartX, startY, part.Row, top, bottom, part.Ends.ConvertAll(id => (MiddleOf(id, x, cardWidth), IsTrunk(id) ? bottom : y[id]))));
            }

            foreach (var row in families.GroupBy(f => (f.Row, f.Top)))
            {
                // Families whose curves would overlap bend at different heights (lanes) in the gap between the rows.
                var spans = row
                    .Select(f =>
                    {
                        var centers = f.Ends.Select(e => e.X).Append(f.StartX).ToList();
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
                    var middleY = (family.Top + family.Bottom) / 2 + (lanes[i] - (laneEnds.Count - 1) / 2.0) * spacing;
                    foreach (var (endX, endY) in family.Ends)
                    {
                        // Straight down between the couple, curved only in the room for it, and straight down again, so that no card is crossed.
                        lines.Add(new GraphLine(
                            $"M {N(family.StartX)} {N(family.StartY)} {Bend(family.StartX, family.Top, endX, family.Bottom, middleY, roundness)}{(endY > family.Bottom ? $" V {N(endY)}" : "")}", false, false));
                    }
                }
            }

            return lines;
        }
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
