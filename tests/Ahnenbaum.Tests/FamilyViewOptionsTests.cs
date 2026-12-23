using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class FamilyViewOptionsTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Survives_being_saved_and_loaded(bool hideInLaws, bool showRelations)
    {
        var loaded = new FamilyViewOptions();
        loaded.Load(new FamilyViewOptions { HideInLaws = hideInLaws, ShowRelations = showRelations }.Save());

        Assert.Equal(hideInLaws, loaded.HideInLaws);
        Assert.Equal(showRelations, loaded.ShowRelations);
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
    }
}
