using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// Lays out everyone connected to a person through parents, children and marriages:
/// one row per generation (oldest at the top), couples side by side, children below their parents.
/// The compact tree does without these rows, see FamilyGraph.Compact.cs. Who is shown is in FamilyGraph.Members.cs, the order of the cards in FamilyGraph.Rows.cs, the lines in FamilyGraph.Lines.cs.
/// </summary>
public static partial class FamilyGraph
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

    /// <param name="people">Those who may be shown.</param>
    /// <param name="marriages">All marriages; those of people not shown are left out.</param>
    /// <param name="rootId">The person in the middle; only those connected to them are placed.</param>
    /// <param name="cardWidth">The width of all cards, see <see cref="CardWidthFor"/>.</param>
    /// <param name="roundness">How round the lines are: from 0 (right angles) over 1 (curves) to 2 (the softest curves). The cards stay where they are.</param>
    /// <param name="compact">Whether people may leave the row of their generation, so that the tree gets less wide.</param>
    /// <param name="everyone">Also those who are hidden, so that siblings keep their order whoever is hidden; <paramref name="people"/> if left out.</param>
    public static FamilyGraphLayout Build(IReadOnlyCollection<Person> people, IReadOnlyCollection<Marriage> marriages, int rootId,
        double cardWidth = CardWidth, double roundness = 1, bool compact = false,
        IReadOnlyCollection<Person>? everyone = null)
    {
        var generations = Connected(people, marriages, rootId);
        if (generations.Count == 0)
        {
            return FamilyGraphLayout.Empty;
        }

        var byId = people.Where(p => generations.ContainsKey(p.Id)).ToDictionary(p => p.Id);
        var shown = marriages.Where(m => byId.ContainsKey(m.Person1Id) && byId.ContainsKey(m.Person2Id)).ToList();
        var order = OrderOfEveryone(everyone ?? people, marriages, rootId);
        var siblings = new SiblingOrder(byId, order.X);
        List<List<List<int>>> start;
        Tree usual;
        if (order.X.Count == byId.Count)
        {
            // The whole family: the same tree whoever is selected.
            generations = order.Generations.ToDictionary(g => g.Key, g => g.Value - order.Generations[rootId]);
            start = order.Rows;
            var direct = DirectLinks(byId);
            usual = new Tree(start, new Arrangement(direct, cardWidth, siblings).Settled(start, order.X), direct);
        }
        else
        {
            var places = byId.Keys.ToDictionary(id => id, id => order.X[id]);
            start = StartingRows(byId, shown, generations).ConvertAll(row => row
                .Select(cluster => places[cluster[0]] > places[cluster[^1]] ? cluster.AsEnumerable().Reverse().ToList() : cluster)
                .OrderBy(cluster => cluster.Average(id => places[id])).ToList());
            usual = Usual(byId, start, cardWidth, siblings, places);
        }

        var (rows, x, links) = compact ? Compacted(byId, start, cardWidth, siblings, usual) : usual;

        return Draw(new Placed(byId, shown, generations, rows, x, links), cardWidth, roundness);
    }

    /// <summary>Everyone with their row and left edge; what is left to do is to draw it.</summary>
    private sealed record Placed(Dictionary<int, Person> ById, List<Marriage> Shown, Dictionary<int, int> Generations,
        List<List<List<int>>> Rows, Dictionary<int, double> X, Links Links);

    private static FamilyGraphLayout Draw(Placed placed, double cardWidth, double roundness)
    {
        var (byId, shown, generations, rows, x, links) = placed;

        // The cards of each row from left to right.
        var ordered = rows.ConvertAll(row => row.SelectMany(cluster => cluster).ToList());
        var places = ordered.SelectMany((row, r) => row.Select((id, i) => (id, Place: (Row: r, Position: i)))).ToDictionary(t => t.id, t => t.Place);
        var drawing = new Drawing(byId, places, links.Trunks, cardWidth, roundness);

        // An arc above the first row, with its rings, needs room there.
        var top = shown.Any(m => places[m.Person1Id].Row == 0 && places[m.Person2Id].Row == 0 && !drawing.Adjacent(m.Person1Id, m.Person2Id)) ? Margin + 20 : Margin;
        var minX = x.Values.Min();
        var cards = new List<GraphCard>();
        for (var r = 0; r < ordered.Count; r++)
        {
            foreach (var id in ordered[r])
            {
                var (left, cardTop) = (x[id] - minX + Margin, top + r * (CardHeight + VerticalGap));
                drawing.Place(id, left, cardTop);
                if (!IsTrunk(id))
                {
                    cards.Add(new GraphCard(byId[id], generations[id], left, cardTop));
                }
            }
        }

        var lines = new List<GraphLine>();
        var rings = new List<GraphRing>();
        foreach (var m in shown)
        {
            var (path, ringX, ringY) = drawing.SpousePath(m.Person1Id, m.Person2Id);
            lines.Add(new GraphLine(path, true, m.Divorced));
            rings.Add(new GraphRing(m, ringX, ringY, drawing.Adjacent(m.Person1Id, m.Person2Id)));
        }

        lines.AddRange(drawing.ChildLines(shown));

        var width = x.Max(p => p.Value + (IsTrunk(p.Key) ? 0 : cardWidth)) - minX + 2 * Margin;
        var height = cards.Max(c => c.Y) + CardHeight + Margin;
        return new FamilyGraphLayout(cards, lines, rings, width, height, cardWidth) { Redraw = other => Draw(placed, cardWidth, other) };
    }
}
