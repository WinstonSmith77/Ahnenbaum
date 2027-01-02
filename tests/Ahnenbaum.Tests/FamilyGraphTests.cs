using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class FamilyGraphTests
{
    private static Person P(int id, int? father = null, int? mother = null, Sex sex = Sex.Unknown) =>
        new() { Id = id, FirstName = $"Person{id}", FatherId = father, MotherId = mother, Sex = sex };

    private static Marriage M(int id, int a, int b, bool divorced = false) =>
        new() { Id = id, Person1Id = a, Person2Id = b, Divorced = divorced };

    // 1 + 2 are married parents of 3; 3 is married to 4, whose parent is 5; 6 is a child of 3 and 4; 7 is unrelated.
    private static readonly Person[] People =
    [
        P(1, sex: Sex.Male), P(2, sex: Sex.Female), P(3, 1, 2, Sex.Male), P(4, 5, null, Sex.Female),
        P(5, sex: Sex.Male), P(6, 3, 4), P(7),
    ];
    private static readonly Marriage[] Marriages = [M(1, 1, 2), M(2, 3, 4)];

    [Fact]
    public void The_largest_family_starts_with_its_first_person()
    {
        // 1 is alone, 2 and 3 are married, 4 to 6 are parents and child.
        Assert.Equal(4, FamilyGraph.LargestFamily([P(6, 4, 5), P(5), P(4), P(3), P(2), P(1)], [M(1, 2, 3)]));
        Assert.Equal(1, FamilyGraph.LargestFamily([P(4), P(3), P(2), P(1)], [M(1, 3, 4), M(2, 1, 2)]));
        Assert.Null(FamilyGraph.LargestFamily([], []));
    }

    [Fact]
    public void Finds_everyone_connected_with_generations()
    {
        var connected = FamilyGraph.Connected(People, Marriages, 1);

        Assert.Equal([1, 2, 3, 4, 5, 6], connected.Keys.Order());
        Assert.Equal(0, connected[1]);
        Assert.Equal(0, connected[2]);
        Assert.Equal(1, connected[3]);
        Assert.Equal(1, connected[4]);
        Assert.Equal(0, connected[5]);
        Assert.Equal(2, connected[6]);
    }

    [Theory]
    [InlineData(1, new[] { 1, 2, 3, 4, 6 })] // Without 5, the parent of the daughter-in-law 4.
    [InlineData(3, new[] { 1, 2, 3, 4, 6 })]
    [InlineData(4, new[] { 3, 4, 5, 6 })] // Seen from 4, the parents of the husband 3 are the in-laws.
    [InlineData(6, new[] { 1, 2, 3, 4, 5, 6 })] // The child is related to both families.
    [InlineData(7, new[] { 7 })]
    [InlineData(99, new int[0])]
    public void Leaves_out_the_families_of_in_laws(int root, int[] expected) =>
        Assert.Equal(expected, FamilyGraph.WithoutInLaws(People, Marriages, root).Select(p => p.Id).Order());

    [Fact]
    public void Keeps_the_other_parent_of_a_child_without_a_marriage() =>
        Assert.Equal([1, 2, 3], FamilyGraph.WithoutInLaws([P(1), P(2, 4), P(3, 1, 2), P(4)], [], 1).Select(p => p.Id).Order());

    [Theory]
    [InlineData(6, new[] { 1, 2, 3, 4, 5, 6 })]
    [InlineData(3, new[] { 1, 2, 3 })] // Without the wife 4 and the child 6.
    [InlineData(4, new[] { 4, 5 })]
    [InlineData(1, new[] { 1 })] // No parents: not even the spouse.
    [InlineData(99, new int[0])]
    public void Shows_only_ancestors(int root, int[] expected)
    {
        var shown = FamilyGraph.OnlyAncestors(People, root);

        Assert.Equal(expected, shown.Select(p => p.Id).Order());
        Assert.Equal(expected, FamilyGraph.Build(shown, Marriages, root).Cards.Select(c => c.Person.Id).Order());
    }

    [Theory]
    [InlineData(AncestorSide.Maternal, new[] { 1, 3, 6, 7 })] // The mother with both her parents.
    [InlineData(AncestorSide.Paternal, new[] { 1, 2, 4, 5 })]
    [InlineData(AncestorSide.Both, new[] { 1, 2, 3, 4, 5, 6, 7 })]
    public void Shows_only_the_ancestors_of_one_side(AncestorSide side, int[] expected)
    {
        Person[] people = [P(1, 2, 3), P(2, 4, 5), P(3, 6, 7), P(4), P(5), P(6), P(7), P(8, 6, 7)];

        var shown = FamilyGraph.OnlyAncestors(people, 1, side);

        Assert.Equal(expected, shown.Select(p => p.Id).Order());
        Assert.Equal(expected, FamilyGraph.Build(shown, [], 1).Cards.Select(c => c.Person.Id).Order());
    }

    [Theory]
    [InlineData(AncestorSide.Maternal, new[] { 1 })]
    [InlineData(AncestorSide.Paternal, new[] { 1, 2 })]
    public void Shows_only_the_person_without_a_parent_on_that_side(AncestorSide side, int[] expected) =>
        Assert.Equal(expected, FamilyGraph.OnlyAncestors([P(1, 2), P(2)], 1, side).Select(p => p.Id).Order());

    [Theory]
    [InlineData(AncestorSide.Both, new[] { 1, 2, 3, 4, 5, 8, 9 })]
    [InlineData(AncestorSide.Maternal, new[] { 1, 3, 8 })] // The father stays left out.
    [InlineData(AncestorSide.Paternal, new[] { 1, 2, 4, 5, 9 })]
    public void Shows_the_other_spouses_of_ancestors_if_wanted(AncestorSide side, int[] expected)
    {
        // The mother married 8 as well, the grandmother 5 married 9, and 10 is the wife of the person.
        Person[] people = [P(1, 2, 3), P(2, 4, 5), P(3), P(4), P(5), P(8), P(9), P(10), P(11, 8, 3)];
        Marriage[] marriages = [M(1, 2, 3), M(2, 3, 8), M(3, 5, 9), M(4, 4, 5), M(5, 1, 10)];

        var shown = FamilyGraph.OnlyAncestors(people, 1, side, marriages);

        Assert.Equal(expected, shown.Select(p => p.Id).Order());
        Assert.Equal(expected, FamilyGraph.Build(shown, marriages, 1).Cards.Select(c => c.Person.Id).Order());
    }

    [Fact]
    public void Only_ancestors_leaves_out_siblings_and_survives_a_loop() =>
        Assert.Equal([1, 2], FamilyGraph.OnlyAncestors([P(1, 2), P(2, 1), P(3, 2)], 1).Select(p => p.Id).Order());

    [Theory]
    [InlineData(1, new[] { 1, 3, 6 })] // Without the wife 2 and the daughter-in-law 4.
    [InlineData(5, new[] { 4, 5, 6 })]
    [InlineData(6, new[] { 6 })] // No children: not even the parents.
    [InlineData(99, new int[0])]
    public void Shows_only_children(int root, int[] expected)
    {
        var shown = FamilyGraph.OnlyChildren(People, root);

        Assert.Equal(expected, shown.Select(p => p.Id).Order());
        Assert.Equal(expected, FamilyGraph.Build(shown, Marriages, root).Cards.Select(c => c.Person.Id).Order());
    }

    [Theory]
    [InlineData(3, new[] { 1, 2, 3, 6 })] // Without the wife 4 and her parent 5.
    [InlineData(4, new[] { 4, 5, 6 })]
    [InlineData(1, new[] { 1, 3, 6 })] // Without the wife 2.
    [InlineData(7, new[] { 7 })]
    [InlineData(99, new int[0])]
    public void Shows_only_ancestors_and_children(int root, int[] expected)
    {
        var shown = FamilyGraph.OnlyAncestorsAndChildren(People, root);

        Assert.Equal(expected, shown.Select(p => p.Id).Order());
        Assert.Equal(expected, FamilyGraph.Build(shown, Marriages, root).Cards.Select(c => c.Person.Id).Order());
    }

    [Theory]
    [InlineData(AncestorSide.Maternal, new[] { 1, 3, 4, 5 })]
    [InlineData(AncestorSide.Paternal, new[] { 1, 2, 5 })]
    [InlineData(AncestorSide.Both, new[] { 1, 2, 3, 4, 5 })]
    public void Limits_the_ancestors_to_one_side_but_keeps_the_children(AncestorSide side, int[] expected) =>
        Assert.Equal(expected, FamilyGraph.OnlyAncestorsAndChildren([P(1, 2, 3), P(2), P(3, 4), P(4), P(5, 1)], 1, side).Select(p => p.Id).Order());

    [Fact]
    public void Only_ancestors_and_children_leaves_out_siblings() =>
        Assert.Equal([1, 2, 4], FamilyGraph.OnlyAncestorsAndChildren([P(1), P(2, 1), P(3, 1), P(4, 2), P(5, 3)], 2).Select(p => p.Id).Order());

    [Fact]
    public void Only_children_leaves_out_the_other_parent_and_survives_a_loop() =>
        Assert.Equal([1, 2], FamilyGraph.OnlyChildren([P(1, 2), P(2, 1, 3), P(3)], 1).Select(p => p.Id).Order());

    [Fact]
    public void Lines_to_children_are_curves_between_the_rows()
    {
        var layout = FamilyGraph.Build(People, Marriages, 1);
        var child = layout.Cards.Single(c => c.Person.Id == 6);

        var lines = layout.Lines.Where(l => !l.IsSpouse).ToList();
        Assert.Equal(3, lines.Count);
        Assert.All(lines, l => Assert.Contains(" C ", l.Path, StringComparison.Ordinal));
        var end = FormattableString.Invariant($" {child.X + layout.CardWidth / 2:0.#####} {child.Y - 8:0.#####} V {child.Y:0.#####}");
        var toChild = Assert.Single(lines, l => l.Path.EndsWith(end, StringComparison.Ordinal));
        Assert.Contains(FormattableString.Invariant($" V {child.Y - FamilyGraph.VerticalGap + 8:0.#####} C "), toChild.Path, StringComparison.Ordinal);
    }

    [Fact]
    public void Lines_to_children_have_right_angles_without_roundness()
    {
        var layout = FamilyGraph.Build(People, Marriages, 1, roundness: 0);
        var child = layout.Cards.Single(c => c.Person.Id == 6);

        Assert.All(layout.Lines, l => Assert.DoesNotContain(" C ", l.Path, StringComparison.Ordinal));
        var end = FormattableString.Invariant($" V {child.Y - FamilyGraph.VerticalGap / 2:0.#####} H {child.X + layout.CardWidth / 2:0.#####} V {child.Y:0.#####}");
        Assert.Single(layout.Lines, l => l.Path.EndsWith(end, StringComparison.Ordinal));
    }

    // 1 has children with 2 and with 3, but 2 and 3 are partners too, so that one couple is not side by side; 7 is a child of people of two generations.
    [Theory]
    [InlineData(.05)]
    [InlineData(.35)]
    [InlineData(.6)]
    [InlineData(.8)]
    [InlineData(1)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void Round_lines_have_no_kinks(double roundness)
    {
        Person[] people = [P(1), P(2), P(3), P(4, 1, 2), P(5, 1, 3), P(6, 2, 3), P(7, 1, 4), P(8, 1, 2)];
        var layout = FamilyGraph.Build(people, [M(1, 1, 2), M(2, 1, 3), M(3, 2, 3), M(4, 1, 4)], 1, roundness: roundness);

        Assert.Contains(layout.Lines, l => l.Path.Contains(" H ", StringComparison.Ordinal) && !l.IsSpouse);
        Assert.Contains(layout.Lines, l => !l.Path.Contains(" H ", StringComparison.Ordinal) && !l.IsSpouse);
        Assert.All(layout.Lines, l =>
        {
            var (turn, bend) = LargestJumps(l.Path);
            Assert.InRange(turn, 0, .1);
            Assert.InRange(bend, 0, .005);
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.5)]
    [InlineData(2)]
    public void Roundness_changes_only_the_lines(double roundness)
    {
        var usual = FamilyGraph.Build(People, Marriages, 1);
        var other = FamilyGraph.Build(People, Marriages, 1, roundness: roundness);

        Assert.Equal(usual.Cards, other.Cards);
        Assert.Equal((usual.Width, usual.Height), (other.Width, other.Height));
        Assert.NotEqual(usual.Lines, other.Lines);
        Assert.Equal(other.Lines, usual.WithRoundness(roundness).Lines);
    }

    /// <summary>
    /// The largest jumps where two parts of an SVG path meet (M, V, H, L and C only): of the direction in degrees, and of the curvature (1 / radius in pixels),
    /// which stand for the first and the second derivative.
    /// </summary>
    private static (double Turn, double Bend) LargestJumps(string path)
    {
        var words = path.Split(' ');
        var next = 0;
        double Number() => double.Parse(words[next++], System.Globalization.CultureInfo.InvariantCulture);
        var (x, y, turn, bend) = (0.0, 0.0, 0.0, 0.0);
        (double Angle, double Curvature)? before = null;
        while (next < words.Length)
        {
            var command = words[next++];
            var points = new List<(double X, double Y)> { (x, y) };
            for (var i = 0; i < (command == "C" ? 3 : 1); i++)
            {
                points.Add(command switch { "V" => (x, Number()), "H" => (Number(), y), _ => (Number(), Number()) });
            }

            (x, y) = points[^1];
            // Without length a part has no direction.
            if (command == "M" || points.TrueForAll(p => Math.Abs(p.X - points[0].X) + Math.Abs(p.Y - points[0].Y) < .001))
            {
                continue;
            }

            var (starts, ends) = (At(points[0], points[1], points[command == "C" ? 2 : 1]), At(points[^1], points[^2], points[command == "C" ? ^3 : ^2]));
            if (before is var (angle, curvature))
            {
                turn = Math.Max(turn, Math.Abs(Math.IEEERemainder(starts.Angle - angle, 360)));
                bend = Math.Max(bend, Math.Abs(starts.Curvature - curvature));
            }

            // Seen backwards from its end, the direction is the opposite and the curve bends to the other side.
            before = (ends.Angle + 180, -ends.Curvature);
        }

        return (turn, bend);

        // At the end a of a Bézier curve whose next control points are b and c.
        static (double Angle, double Curvature) At((double X, double Y) a, (double X, double Y) b, (double X, double Y) c)
        {
            var (first, second) = ((X: b.X - a.X, Y: b.Y - a.Y), (X: c.X - b.X, Y: c.Y - b.Y));
            var length = Math.Sqrt(first.X * first.X + first.Y * first.Y);
            return (Math.Atan2(first.Y, first.X) * 180 / Math.PI, 2.0 / 3 * (first.X * second.Y - first.Y * second.X) / (length * length * length));
        }
    }

    [Fact]
    public void Unknown_root_gives_empty_layout() =>
        Assert.Empty(FamilyGraph.Build(People, Marriages, 99).Cards);

    [Fact]
    public void Single_person_is_laid_out_alone()
    {
        var layout = FamilyGraph.Build(People, Marriages, 7);

        var card = Assert.Single(layout.Cards);
        Assert.Equal(7, card.Person.Id);
        Assert.Empty(layout.Lines);
    }

    [Fact]
    public void Parents_are_above_children_and_cards_do_not_overlap()
    {
        var layout = FamilyGraph.Build(People, Marriages, 6);
        var card = layout.Cards.ToDictionary(c => c.Person.Id);

        Assert.Equal(6, layout.Cards.Count);
        foreach (var person in People.Where(p => card.ContainsKey(p.Id)))
        {
            foreach (var parent in new[] { person.FatherId, person.MotherId }.OfType<int>())
            {
                Assert.True(card[parent].Y < card[person.Id].Y);
            }
        }

        foreach (var row in layout.Cards.GroupBy(c => c.Y))
        {
            var xs = row.Select(c => c.X).Order().ToList();
            for (var i = 1; i < xs.Count; i++)
            {
                Assert.True(xs[i] - xs[i - 1] >= FamilyGraph.CardWidth);
            }
        }

        Assert.All(layout.Cards, c => Assert.True(c.X >= 0 && c.X + FamilyGraph.CardWidth <= layout.Width));
    }

    [Fact]
    public void Spouses_sit_next_to_each_other()
    {
        var layout = FamilyGraph.Build(People, Marriages, 1);
        var card = layout.Cards.ToDictionary(c => c.Person.Id);

        foreach (var (a, b) in new[] { (1, 2), (3, 4) })
        {
            Assert.Equal(card[a].Y, card[b].Y);
            Assert.Equal(FamilyGraph.CardWidth + FamilyGraph.HorizontalGap, Math.Abs(card[a].X - card[b].X));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Parents_without_a_marriage_are_joined_by_a_line_too(bool compact)
    {
        // Otherwise the line to their two children would start in the empty gap between them.
        var layout = FamilyGraph.Build([P(1, sex: Sex.Male), P(2, sex: Sex.Female), P(3, 1, 2), P(4, 1, 2)], [], 3, compact: compact);

        Assert.Empty(layout.Rings);
        Assert.DoesNotContain(layout.Lines, l => l.IsSpouse || l.Dashed);
        var parents = layout.Cards.Where(c => c.Person.Id <= 2).OrderBy(c => c.X).ToList();
        var between = FormattableString.Invariant($"M {parents[0].X + layout.CardWidth:0.#####} {parents[0].Y + FamilyGraph.CardHeight / 2:0.#####} H {parents[1].X:0.#####}");
        Assert.Single(layout.Lines, l => l.Path == between);
        Assert.Equal(3, layout.Lines.Count);
    }

    [Fact]
    public void Draws_spouse_and_child_lines_with_divorce_dashed()
    {
        var layout = FamilyGraph.Build(People, [M(1, 1, 2, divorced: true), M(2, 3, 4)], 1);

        Assert.Equal(2, layout.Lines.Count(l => l.IsSpouse));
        Assert.Single(layout.Lines, l => l.Dashed);
        // Children with parents in the graph: 3 (one line from the couple), 4 (from 5), 6 (from the couple).
        Assert.Equal(3, layout.Lines.Count(l => !l.IsSpouse));
    }

    [Fact]
    public void Leaves_room_for_rings_above_the_first_row()
    {
        // One of the three spouses cannot stand next to him: an arc leads there above the cards.
        var people = Enumerable.Range(1, 4).Select(id => new Person { Id = id, FirstName = $"P{id}" }).ToList();
        var layout = FamilyGraph.Build(people, [M(1, 1, 2), M(2, 1, 3), M(3, 1, 4)], 1);

        Assert.Contains(layout.Rings, r => !r.SideBySide);
        Assert.All(layout.Rings, r => Assert.True(r.Y >= 14));
        Assert.All(layout.Rings.Where(r => !r.SideBySide), r => Assert.True(r.Y < layout.Cards.Min(c => c.Y)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Someone_married_twice_stands_between_both_spouses(int root)
    {
        var layout = FamilyGraph.Build([P(1), P(2), P(3)], [M(1, 1, 2), M(2, 1, 3)], root);

        Assert.Equal(1, layout.Cards.OrderBy(c => c.X).ElementAt(1).Person.Id);
        Assert.All(layout.Rings, r => Assert.True(r.SideBySide));
    }

    [Fact]
    public void Puts_rings_in_the_middle_between_spouses()
    {
        var layout = FamilyGraph.Build(People, [M(1, 1, 2, divorced: true), M(2, 3, 4)], 1);
        var card = layout.Cards.ToDictionary(c => c.Person.Id);

        Assert.Equal(2, layout.Rings.Count);
        var ring = layout.Rings.Single(r => r.Marriage.Id == 1);
        Assert.True(ring.Marriage.Divorced);
        var (left, right) = card[1].X < card[2].X ? (card[1], card[2]) : (card[2], card[1]);
        Assert.Equal((left.X + FamilyGraph.CardWidth + right.X) / 2, ring.X);
        Assert.Equal(left.Y + FamilyGraph.CardHeight / 2, ring.Y);
    }

    [Fact]
    public void Cards_get_wider_for_long_names_but_not_too_wide()
    {
        Assert.Equal(FamilyGraph.CardWidth, FamilyGraph.CardWidthFor([("Sven Meyer", false)]));
        Assert.Equal(FamilyGraph.CardWidth, FamilyGraph.CardWidthFor([]));

        var nickname = FamilyGraph.CardWidthFor([("Sven Meyer", false), ("Maximilian „Opa Maxi“ Müller-Lüdenscheidt", false)]);
        Assert.InRange(nickname, FamilyGraph.CardWidth + 1, FamilyGraph.MaxCardWidth);
        Assert.True(FamilyGraph.CardWidthFor([("Maximilian „Opa“ Müller", true)]) > FamilyGraph.CardWidthFor([("Maximilian „Opa“ Müller", false)]));
        // The usual dates fit without wider cards; many first names need them.
        Assert.Equal(FamilyGraph.CardWidth, FamilyGraph.CardWidthFor([("Sven Meyer", false)], [("* 12. September 1850", false)]));
        Assert.True(FamilyGraph.CardWidthFor([("Sven Meyer", false)], [("Sven Maximilian Karl Friedrich", false)]) > FamilyGraph.CardWidth);
        Assert.Equal(FamilyGraph.MaxCardWidth, FamilyGraph.CardWidthFor([(new string('W', 100), false)]));
    }

    // Two made-up families joined by the marriage of 7 and 23: his has many cousins, hers goes back one more generation.
    private static readonly Person[] LargeFamily =
    [
        P(1), P(2), P(3, 1, 2), P(4, 1, 2), P(5, 1, 2), P(6), P(7, 3, 6), P(8, 3, 6), P(9), P(10, 4, 9), P(11, 5), P(12, 11),
        P(13), P(14), P(15, 13, 14), P(16), P(17), P(18, 16, 17), P(19, 15, 18), P(20), P(21), P(22, 20, 21), P(23, 19, 22), P(24, 19, 22),
        P(25, 7, 23), P(26, 7, 23), P(27), P(28, 24, 27), P(29),
    ];
    private static readonly Marriage[] LargeFamilyMarriages = [M(1, 7, 23), M(2, 8, 29)];

    [Theory]
    [InlineData(25, 1)]
    [InlineData(7, 0)]
    [InlineData(12, 2)]
    [InlineData(13, .5)]
    public void The_compact_tree_is_shown_larger_and_no_line_crosses_a_card(int root, double roundness)
    {
        // As wide as cards with photos often are.
        var usual = FamilyGraph.Build(LargeFamily, LargeFamilyMarriages, root, cardWidth: 280);
        var layout = FamilyGraph.Build(LargeFamily, LargeFamilyMarriages, root, cardWidth: 280, roundness, compact: true);

        Assert.Equal(LargeFamily.Length, layout.Cards.Count);
        // As much as fits into a window 2.5 times wider than high.
        static double Size(FamilyGraphLayout l) => Math.Max(l.Width, l.Height * 2.5);
        Assert.True(Size(layout) < Size(usual) * .95, $"{layout.Width} × {layout.Height} instead of {usual.Width} × {usual.Height}");
        CheckCompact(layout);
        CheckLines(layout);
    }

    [Theory]
    [InlineData(25, 1)]
    [InlineData(7, 0)]
    [InlineData(12, 2)]
    [InlineData(13, .5)]
    public void The_ultracompact_tree_is_shown_larger_still(int root, double roundness)
    {
        var compact = FamilyGraph.Build(LargeFamily, LargeFamilyMarriages, root, cardWidth: 280, compact: true);
        var layout = FamilyGraph.Build(LargeFamily, LargeFamilyMarriages, root, cardWidth: 280, roundness, compact: true, ultracompact: true);

        Assert.Equal(LargeFamily.Length, layout.Cards.Count);
        static double Size(FamilyGraphLayout l) => Math.Max(l.Width, l.Height * 2.5);
        Assert.True(Size(layout) < Size(compact) * .95, $"{layout.Width} × {layout.Height} instead of {compact.Width} × {compact.Height}");
        CheckCompact(layout);
        CheckLines(layout);
        // The other lines keep the heights.
        Assert.Equal(layout.Cards, layout.WithRoundness(1).Cards);
        CheckLines(layout.WithRoundness(1));
    }

    [Fact]
    public void Cards_leave_their_rows_in_the_ultracompact_tree()
    {
        // Not with every width of the cards: another one can lead to another tree.
        var layouts = new[] { 170, 210, 250, 290, 330 }
            .Select(width => FamilyGraph.Build(LargeFamily, LargeFamilyMarriages, 25, width, compact: true, ultracompact: true)).ToList();

        Assert.All(layouts, CheckCompact);
        Assert.All(layouts, CheckLines);
        // Closer below each other than a card is high: beside each other, but not in a row.
        Assert.Contains(layouts, layout =>
        {
            var heights = layout.Cards.Select(c => c.Y).Distinct().Order().ToList();
            return heights.Zip(heights.Skip(1)).Any(pair => pair.Second - pair.First < FamilyGraph.CardHeight);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lines_passing_a_row_swing_out_only_around_something(bool extra)
    {
        // The slowest test of all: several families at the same time, but not on all processors, as other tests run next to it.
        var found = Enumerable.Range(0, 150).AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Clamp(Environment.ProcessorCount / 2, 1, 4)).SelectMany(seed =>
        {
            var (people, marriages) = RandomFamily(seed);
            return new[] { 210, 290 }
                .Where(width => Detours(FamilyGraph.Build(people, marriages, people.Length, width, compact: true, ultracompact: extra)) > 0)
                .Select(width => $"seed {seed}, {people.Length} people, width {width}");
        });

        Assert.Empty(found);
    }

    /// <summary>A made-up family of four or five generations, always the same for a seed: some children marry, some of these partners have parents of their own.</summary>
    private static (Person[] People, Marriage[] Marriages) RandomFamily(int seed)
    {
        // Not for security: the family has to be the same in every run.
#pragma warning disable CA5394
        var random = new Random(seed);
        var people = new List<Person>();
        var marriages = new List<Marriage>();
        Person Add(int? father = null, int? mother = null)
        {
            people.Add(P(people.Count + 1, father, mother));
            return people[^1];
        }

        (int, int) Couple(int first, int second)
        {
            marriages.Add(M(marriages.Count + 1, first, second));
            return (first, second);
        }

        var couples = new List<(int, int)> { Couple(Add().Id, Add().Id) };
        for (var generation = 0; generation < 4; generation++)
        {
            var next = new List<(int, int)>();
            foreach (var (father, mother) in couples)
            {
                for (var children = random.Next(1, 4); children > 0; children--)
                {
                    var child = Add(father, mother);
                    if (random.Next(2) == 0 && next.Count < 6)
                    {
                        var (first, second) = random.Next(2) == 0 ? Couple(Add().Id, Add().Id) : (0, 0);
                        var partner = first == 0 ? Add() : Add(first, second);
                        next.Add(Couple(child.Id, partner.Id));
                    }
                }
            }

            couples = next;
        }

#pragma warning restore CA5394
        return ([.. people], [.. marriages]);
    }

    /// <summary>How often a line passing a row is further to the side than its two ends, with nothing next to it that it goes around.</summary>
    private static int Detours(FamilyGraphLayout layout)
    {
        var lines = layout.Lines.Where(l => !l.IsSpouse).Select(l => PointsOf(l.Path).ToList()).ToList();
        static bool Same((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) < 1 && Math.Abs(a.Y - b.Y) < 1;
        // A line passes a row where one ends and another one starts.
        var joints = lines.Select(l => l[^1]).Distinct()
            .Select(at => (At: at, From: lines.Where(l => Same(l[^1], at)).Select(l => l[0].X).First(), To: lines.Where(l => Same(l[0], at)).Select(l => l[^1].X).ToList()))
            .Where(j => j.To.Count > 0).ToList();
        return joints.Count(joint =>
        {
            var (at, from, to) = joint;
            var nearest = Math.Clamp(at.X, Math.Min(from, to.Min()), Math.Max(from, to.Max()));
            var side = Math.Sign(nearest - at.X);
            // On its way back there must be a card or another such line right next to it (24: the room beside a line).
            return Math.Abs(nearest - at.X) >= 1
                && !layout.Cards.Any(c => at.Y < c.Y + FamilyGraph.CardHeight && at.Y + FamilyGraph.CardHeight > c.Y
                    && Math.Abs((side > 0 ? c.X : c.X + layout.CardWidth) - at.X - side * 24) < 1)
                && !joints.Any(other => Math.Abs(other.At.Y - at.Y) < 1 && Math.Abs(other.At.X - at.X - side * 24) < 1);
        });
    }

    [Fact]
    public void Grandparents_stay_in_one_row_if_one_more_card_in_a_row_makes_that_possible()
    {
        // Numbered as in a pedigree: the parents of n are 2n and 2n + 1. Of the oldest two generations some are unknown.
        int[] known = [.. Enumerable.Range(1, 31).Except([20, 21, 28]), 48, 49, 50, 51, 54, 55];
        int? Known(int id) => known.Contains(id) ? id : null;
        var people = known.Select(id => P(id, Known(2 * id), Known(2 * id + 1), id % 2 == 0 ? Sex.Male : Sex.Female)).ToList();
        var marriages = known.Where(id => id % 2 == 0 && known.Contains(id + 1)).Select(id => M(id, id, id + 1)).ToList();

        var layout = FamilyGraph.Build(people, marriages, 1, 313, compact: true, ultracompact: true);

        CheckCompact(layout);
        CheckLines(layout);
        // All grandparents are in one row, below all their parents.
        Assert.Single(layout.Cards.Where(c => c.Person.Id is >= 4 and < 8).Select(c => c.Y).Distinct());
    }

    [Fact]
    public void Ultracompact_changes_nothing_without_compact()
    {
        var usual = FamilyGraph.Build(LargeFamily, LargeFamilyMarriages, 25);
        var layout = FamilyGraph.Build(LargeFamily, LargeFamilyMarriages, 25, ultracompact: true);

        Assert.Equal(usual.Cards, layout.Cards);
        Assert.Equal(usual.Lines, layout.Lines);
    }

    /// <summary>No line to a child crosses a card.</summary>
    private static void CheckLines(FamilyGraphLayout layout) =>
        Assert.All(layout.Lines.Where(l => !l.IsSpouse), line => Assert.All(PointsOf(line.Path), point => Assert.DoesNotContain(layout.Cards, c =>
            point.X > c.X + 1 && point.X < c.X + layout.CardWidth - 1 && point.Y > c.Y + 1 && point.Y < c.Y + FamilyGraph.CardHeight - 1)));

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Siblings_do_not_change_sides_when_another_person_is_selected(bool compact, bool hideInLaws)
    {
        var siblings = LargeFamily.Where(p => p.ParentIds.Any()).GroupBy(p => string.Join(',', p.ParentIds), p => p.Id).Where(g => g.Count() > 1).ToList();
        var orders = new Dictionary<string, string>();
        foreach (var root in LargeFamily.Select(p => p.Id))
        {
            var shown = hideInLaws ? FamilyGraph.WithoutInLaws(LargeFamily, LargeFamilyMarriages, root) : [.. LargeFamily];
            // Nicknames, and with them the width of the cards, depend on who is selected.
            var card = FamilyGraph.Build(shown, LargeFamilyMarriages, root, root % 2 == 0 ? 280 : 300, compact: compact, everyone: LargeFamily)
                .Cards.ToDictionary(c => c.Person.Id);
            // In the compact tree siblings may be in different rows, where nobody is beside the other.
            foreach (var family in siblings.Where(f => f.All(card.ContainsKey) && f.Select(id => card[id].Y).Distinct().Count() == 1))
            {
                var order = string.Join(',', family.OrderBy(id => card[id].X));
                Assert.Equal(orders.GetValueOrDefault(family.Key, order), order);
                orders[family.Key] = order;
            }
        }

        Assert.NotEmpty(orders);
    }

    [Fact]
    public void Selecting_another_person_moves_nobody()
    {
        var places = LargeFamily.Select(root => FamilyGraph.Build(LargeFamily, LargeFamilyMarriages, root.Id).Cards.OrderBy(c => c.Person.Id).Select(c => (c.X, c.Y)).ToList()).ToList();

        Assert.All(places, p => Assert.Equal(places[0], p));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_compact_tree_spreads_many_children_over_several_rows(bool extra)
    {
        Person[] people = [P(1), P(2), .. Enumerable.Range(3, 12).Select(id => P(id, 1, 2)), P(20, 5)];
        var layout = FamilyGraph.Build(people, [M(1, 1, 2)], 1, compact: true, ultracompact: extra);

        CheckCompact(layout);
        Assert.True(layout.Width < FamilyGraph.Build(people, [M(1, 1, 2)], 1).Width * .7);
        Assert.True(layout.Cards.Where(c => c.Person.FatherId == 1).Select(c => c.Y).Distinct().Count() > 1);
        // The generation is still that of the family, not the row.
        Assert.All(layout.Cards.Where(c => c.Person.FatherId == 1), c => Assert.Equal(1, c.Generation));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_compact_tree_survives_marriages_between_generations_and_loops(bool extra)
    {
        // 5 marries his niece 6; 8 and 9 are each other's parents.
        Person[] people = [P(1), P(2), P(3, 1, 2), P(4), P(5, 1, 2), P(6, 3, 4), P(7, 5, 6), P(8, 9), P(9, 8), P(10, 8, 7)];
        var layout = FamilyGraph.Build(people, [M(1, 1, 2), M(2, 5, 6)], 7, compact: true, ultracompact: extra);

        Assert.Equal(people.Length, layout.Cards.Count);
        Assert.Equal(people.Length, layout.Cards.Select(c => (c.X, c.Y)).Distinct().Count());
        Assert.Single(FamilyGraph.Build([P(1)], [], 1, compact: true, ultracompact: extra).Cards);
    }

    /// <summary>Children below their parents, no card on another one or outside, and couples side by side.</summary>
    private static void CheckCompact(FamilyGraphLayout layout)
    {
        Assert.All(layout.Cards, a => Assert.DoesNotContain(layout.Cards, b =>
            a != b && Math.Abs(a.X - b.X) < layout.CardWidth && Math.Abs(a.Y - b.Y) < FamilyGraph.CardHeight + 20));
        var card = layout.Cards.ToDictionary(c => c.Person.Id);
        Assert.All(layout.Cards, c => Assert.All(c.Person.ParentIds, p => Assert.True(card[p].Y < c.Y)));
        Assert.All(layout.Cards.GroupBy(c => c.Y).Select(r => r.Select(c => c.X).Order().ToList()),
            xs => Assert.All(xs.Zip(xs.Skip(1)), pair => Assert.True(pair.Second - pair.First >= layout.CardWidth + FamilyGraph.HorizontalGap - .01)));
        Assert.All(layout.Cards, c => Assert.True(c.X >= 0 && c.X + layout.CardWidth <= layout.Width && c.Y + FamilyGraph.CardHeight <= layout.Height));
        Assert.All(layout.Rings, r => Assert.True(r.SideBySide));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_line_between_neighbours_ends_at_both_cards(bool ultracompact)
    {
        // The neighbours at different heights come with seed 11.
        for (var seed = 0; seed < 40; seed++)
        {
            var (people, marriages) = RandomFamily(seed);
#pragma warning disable CA5394 // Not for security.
            var random = new Random(seed);
            // Further marriages, also between generations and relatives.
            List<Marriage> all = [.. marriages];
            for (var i = 0; i < 3; i++)
            {
                var (a, b) = (random.Next(1, people.Length + 1), random.Next(1, people.Length + 1));
                if (a != b && !all.Exists(m => (m.Person1Id == a && m.Person2Id == b) || (m.Person1Id == b && m.Person2Id == a)))
                {
                    all.Add(M(all.Count + 1, a, b));
                }
            }
#pragma warning restore CA5394

            var layout = FamilyGraph.Build(people, all, 1, compact: true, ultracompact: ultracompact);
            var cards = layout.Cards.ToDictionary(c => c.Person.Id);
            // Each marriage has its line and its rings at the same place in both lists. The points of a curve start and end a little inside it.
            foreach (var (ring, line) in layout.Rings.Zip(layout.Lines).Where(p => p.First.SideBySide))
            {
                Assert.True(line.IsSpouse);
                var couple = new[] { cards[ring.Marriage.Person1Id], cards[ring.Marriage.Person2Id] }.OrderBy(c => c.X).ToList();
                var points = PointsOf(line.Path);
                var expected = new[] { couple[0].X + layout.CardWidth, couple[0].Y + FamilyGraph.CardHeight / 2, couple[1].X, couple[1].Y + FamilyGraph.CardHeight / 2 };
                Assert.All(expected.Zip([points[0].X, points[0].Y, points[^1].X, points[^1].Y]), p => Assert.Equal(p.First, p.Second, 3.0));
                Assert.Contains(points, p => Math.Abs(p.X - ring.X) < 3 && Math.Abs(p.Y - ring.Y) < 10);
            }
        }
    }

    /// <summary>Points along a line, close together.</summary>
    private static List<(double X, double Y)> PointsOf(string path)
    {
        var words = path.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var points = new List<(double X, double Y)>();
        var at = (X: 0.0, Y: 0.0);
        for (var i = 0; i < words.Length;)
        {
            var command = words[i++];
            double Next() => double.Parse(words[i++], System.Globalization.CultureInfo.InvariantCulture);
            var from = at;
            (double X, double Y) a, b;
            switch (command)
            {
                case "V":
                    at = (at.X, Next());
                    (a, b) = (from, at);
                    break;
                case "H":
                    at = (Next(), at.Y);
                    (a, b) = (from, at);
                    break;
                case "C":
                    (a, b, at) = ((Next(), Next()), (Next(), Next()), (Next(), Next()));
                    break;
                default:
                    at = (Next(), Next());
                    (a, b) = (command == "M" ? at : from, at);
                    from = a;
                    break;
            }

            for (var t = 0.0; t <= 1; t += .02)
            {
                var u = 1 - t;
                points.Add((u * u * u * from.X + 3 * u * u * t * a.X + 3 * u * t * t * b.X + t * t * t * at.X,
                    u * u * u * from.Y + 3 * u * u * t * a.Y + 3 * u * t * t * b.Y + t * t * t * at.Y));
            }
        }

        return points;
    }

    [Theory]
    [InlineData(25)]
    [InlineData(7)]
    [InlineData(12)]
    [InlineData(13)]
    public void Large_families_stay_close_together(int root)
    {
        var layout = FamilyGraph.Build(LargeFamily, LargeFamilyMarriages, root);

        Assert.Equal(LargeFamily.Length, layout.Cards.Count);
        const double Step = FamilyGraph.CardWidth + FamilyGraph.HorizontalGap;
        var rows = layout.Cards.GroupBy(c => c.Y).Select(r => r.Select(c => c.X).Order().ToList()).ToList();
        Assert.All(rows, xs => Assert.All(xs.Zip(xs.Skip(1)), pair => Assert.True(pair.Second - pair.First >= Step - .01)));
        // The fullest row decides how wide the tree has to be; a little more keeps the children below their parents.
        Assert.InRange(layout.Width / (rows.Max(r => r.Count) * Step), 0, 1.3);
    }

    [Fact]
    public void A_child_is_right_below_its_parents()
    {
        var layout = FamilyGraph.Build([P(1), P(2), P(3, 1, 2)], [M(1, 1, 2)], 3);
        var card = layout.Cards.ToDictionary(c => c.Person.Id);

        Assert.Equal((card[1].X + card[2].X) / 2, card[3].X, .01);
    }

    [Fact]
    public void Wider_cards_do_not_overlap()
    {
        var father = new Person { Id = 1, FirstName = "John" };
        var mother = new Person { Id = 2, FirstName = "Jane" };
        var children = Enumerable.Range(3, 3).Select(id => new Person { Id = id, FirstName = $"Child{id}", FatherId = 1, MotherId = 2 });
        var marriages = new[] { new Marriage { Id = 1, Person1Id = 1, Person2Id = 2 } };

        var layout = FamilyGraph.Build([father, mother, .. children], marriages, 1, cardWidth: 260);

        Assert.Equal(260, layout.CardWidth);
        foreach (var row in layout.Cards.GroupBy(c => c.Y))
        {
            var xs = row.Select(c => c.X).Order().ToList();
            Assert.All(xs.Zip(xs.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 260 + FamilyGraph.HorizontalGap - 0.01));
        }

        Assert.All(layout.Cards, c => Assert.True(c.X + 260 <= layout.Width));
    }
}
