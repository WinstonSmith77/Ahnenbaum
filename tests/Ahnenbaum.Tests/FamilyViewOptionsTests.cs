using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class FamilyViewOptionsTests
{
    [Theory]
    [InlineData(AncestorSide.Both)]
    [InlineData(AncestorSide.Maternal)]
    [InlineData(AncestorSide.Paternal)]
    public void Keeps_the_side_of_the_ancestors(AncestorSide side)
    {
        var loaded = new FamilyViewOptions();
        loaded.Load(new FamilyViewOptions { Part = FamilyPart.Ancestors, Side = side }.Save());

        Assert.Equal((FamilyPart.Ancestors, side), (loaded.Part, loaded.Side));
    }

    [Theory]
    [InlineData(false, false, FamilyPart.Everyone)]
    [InlineData(true, false, FamilyPart.Everyone)]
    [InlineData(false, true, FamilyPart.Everyone)]
    [InlineData(false, false, FamilyPart.Ancestors)]
    [InlineData(false, false, FamilyPart.Children)]
    [InlineData(false, false, FamilyPart.AncestorsAndChildren)]
    [InlineData(true, true, FamilyPart.Ancestors)]
    [InlineData(true, true, FamilyPart.Children)]
    public void Survives_being_saved_and_loaded(bool hideInLaws, bool showRelations, FamilyPart part)
    {
        var loaded = new FamilyViewOptions();
        loaded.Load(new FamilyViewOptions { HideInLaws = hideInLaws, ShowRelations = showRelations, Part = part }.Save());

        Assert.Equal(hideInLaws, loaded.HideInLaws);
        Assert.Equal(showRelations, loaded.ShowRelations);
        Assert.Equal(part, loaded.Part);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Keeps_whether_the_golden_years_are_shown(bool shown)
    {
        var loaded = new FamilyViewOptions { ShowGoldenYears = !shown };
        loaded.Load(new FamilyViewOptions { ShowGoldenYears = shown }.Save());

        Assert.Equal(shown, loaded.ShowGoldenYears);
        Assert.False(new FamilyViewOptions().ShowGoldenYears);
    }

    [Theory]
    [InlineData(TreeLayout.Normal)]
    [InlineData(TreeLayout.Compact)]
    [InlineData(TreeLayout.Ultracompact)]
    public void Keeps_the_layout_of_the_tree(TreeLayout layout)
    {
        var loaded = new FamilyViewOptions { Layout = layout == TreeLayout.Normal ? TreeLayout.Ultracompact : TreeLayout.Normal };
        loaded.Load(new FamilyViewOptions { Layout = layout, ShowRelations = true }.Save());

        Assert.Equal(layout, loaded.Layout);
        Assert.True(loaded.ShowRelations);
    }

    [Theory]
    [InlineData(true, false, false, PlaceKind.Marriage, PlaceKind.Death)]
    [InlineData(false, true, false, PlaceKind.Birth, PlaceKind.Death)]
    [InlineData(false, false, true, PlaceKind.Birth, PlaceKind.Marriage)]
    [InlineData(true, true, true)]
    public void Keeps_which_places_the_map_shows(bool noBirths, bool noMarriages, bool noDeaths, params PlaceKind[] expected)
    {
        var loaded = new FamilyViewOptions();
        loaded.Load(new FamilyViewOptions { HideBirths = noBirths, HideMarriages = noMarriages, HideDeaths = noDeaths }.Save());
        Assert.Equal(expected, loaded.MapKinds);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(35)]
    [InlineData(100)]
    [InlineData(200)]
    public void Keeps_the_roundness_of_the_lines(int roundness)
    {
        var loaded = new FamilyViewOptions();
        loaded.Load(new FamilyViewOptions { Roundness = roundness, ShowRelations = true }.Save());

        Assert.Equal(roundness, loaded.Roundness);
        Assert.True(loaded.ShowRelations);
    }

    [Fact]
    public void Keeps_the_choice_of_other_spouses()
    {
        var loaded = new FamilyViewOptions();
        loaded.Load(new FamilyViewOptions { ShowOtherSpouses = true }.Save());
        Assert.True(loaded.ShowOtherSpouses);

        loaded.Load(new FamilyViewOptions().Save());
        Assert.False(loaded.ShowOtherSpouses);
    }

    [Theory]
    [InlineData("roundness-")]
    [InlineData("roundness--5")]
    [InlineData("relations")]
    public void Lines_are_curves_without_a_valid_roundness(string cookie)
    {
        var options = new FamilyViewOptions();
        options.Load(cookie);

        Assert.Equal(FamilyViewOptions.DefaultRoundness, options.Roundness);
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData("line-width-", 5)]
    [InlineData("roundness-50.line-width-3", 3)]
    [InlineData("line-width-0", 1)]
    [InlineData("line-width-99", 10)]
    public void Reads_the_width_of_the_lines(string? cookie, int expected)
    {
        var options = new FamilyViewOptions();
        options.Load(cookie);

        Assert.Equal(expected, options.LineWidth);
        // Saved and loaded again it stays the same.
        var again = new FamilyViewOptions();
        again.Load(options.Save());
        Assert.Equal((options.LineWidth, options.Roundness), (again.LineWidth, again.Roundness));
    }

    [Fact]
    public void Lines_get_no_rounder_than_the_maximum()
    {
        var options = new FamilyViewOptions();
        options.Load("roundness-999");

        Assert.Equal(FamilyViewOptions.MaxRoundness, options.Roundness);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("something else")]
    public void Starts_with_everyone_in_an_ultracompact_tree(string? cookie)
    {
        var options = new FamilyViewOptions();
        Assert.Equal(TreeLayout.Ultracompact, options.Layout);
        options.Load(cookie);

        Assert.Equal(TreeLayout.Ultracompact, options.Layout);
        Assert.False(options.HideInLaws);
        Assert.False(options.ShowRelations);
        Assert.Equal(FamilyPart.Everyone, options.Part);
    }
}
