using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class FamilyViewOptionsTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    public void Survives_being_saved_and_loaded(bool hideInLaws, bool showRelations, bool onlyAncestors)
    {
        var loaded = new FamilyViewOptions();
        loaded.Load(new FamilyViewOptions { HideInLaws = hideInLaws, ShowRelations = showRelations, OnlyAncestors = onlyAncestors }.Save());

        Assert.Equal(hideInLaws, loaded.HideInLaws);
        Assert.Equal(showRelations, loaded.ShowRelations);
        Assert.Equal(onlyAncestors, loaded.OnlyAncestors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("something else")]
    public void Starts_with_nothing_switched_on(string? cookie)
    {
        var options = new FamilyViewOptions();
        options.Load(cookie);

        Assert.False(options.HideInLaws);
        Assert.False(options.ShowRelations);
        Assert.False(options.OnlyAncestors);
    }
}
