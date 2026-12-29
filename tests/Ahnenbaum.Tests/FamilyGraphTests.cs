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
    [Theory]
    [InlineData(25)]
    [InlineData(7)]
    [InlineData(12)]
    [InlineData(13)]
    public void Large_families_stay_close_together(int root)
    {
        Person[] people =
        [
            P(1), P(2), P(3, 1, 2), P(4, 1, 2), P(5, 1, 2), P(6), P(7, 3, 6), P(8, 3, 6), P(9), P(10, 4, 9), P(11, 5), P(12, 11),
            P(13), P(14), P(15, 13, 14), P(16), P(17), P(18, 16, 17), P(19, 15, 18), P(20), P(21), P(22, 20, 21), P(23, 19, 22), P(24, 19, 22),
            P(25, 7, 23), P(26, 7, 23), P(27), P(28, 24, 27), P(29),
        ];
        Marriage[] marriages = [M(1, 7, 23), M(2, 8, 29)];

        var layout = FamilyGraph.Build(people, marriages, root);

        Assert.Equal(people.Length, layout.Cards.Count);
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
