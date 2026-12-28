using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class FamilyViewOptionsTests
{
    [Theory]
    [InlineData(false, false, FamilyPart.Everyone)]
    [InlineData(true, false, FamilyPart.Everyone)]
    [InlineData(false, true, FamilyPart.Everyone)]
    [InlineData(false, false, FamilyPart.Ancestors)]
    [InlineData(false, false, FamilyPart.Children)]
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
    [InlineData(null)]
    [InlineData("")]
    [InlineData("something else")]
    public void Starts_with_nothing_switched_on(string? cookie)
    {
        var options = new FamilyViewOptions();
        options.Load(cookie);

        Assert.False(options.HideInLaws);
        Assert.False(options.ShowRelations);
        Assert.Equal(FamilyPart.Everyone, options.Part);
    }
}
