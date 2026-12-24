using Ahnenbaum.Web.Components;

namespace Ahnenbaum.Tests;

public sealed class PhotoChoiceTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0];
    private static readonly DateTime SavedAt = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Shows_the_saved_photo_until_it_is_replaced_or_removed()
    {
        var choice = new PhotoChoice(7, SavedAt);
        Assert.Equal($"photos/7?v={SavedAt.Ticks}", choice.Source);

        choice.Use(Jpeg);
        Assert.StartsWith("data:image/jpeg;base64,", choice.Source, StringComparison.Ordinal);
        Assert.Same(Jpeg, choice.New);

        choice.Remove();
        Assert.Null(choice.Source);
        Assert.Null(choice.New);
        Assert.True(choice.Removed);
    }

    [Fact]
    public void Without_a_photo_shows_none()
    {
        Assert.Null(new PhotoChoice(null, null).Source);
        Assert.Null(new PhotoChoice(7, null).Source);
    }

    [Fact]
    public void An_undated_photo_is_shown_but_only_used_when_decided()
    {
        var choice = new PhotoChoice(7, SavedAt);
        var before = choice.State;

        choice.Hold(Jpeg);
        Assert.StartsWith("data:", choice.Source, StringComparison.Ordinal);
        Assert.Null(choice.New);
        Assert.NotEqual(before, choice.State);

        choice.DropUndated();
        Assert.Equal($"photos/7?v={SavedAt.Ticks}", choice.Source);
        Assert.Equal(before, choice.State);

        choice.Hold(Jpeg);
        choice.UseUndated();
        Assert.Null(choice.Undated);
        Assert.Same(Jpeg, choice.New);
    }

    [Fact]
    public void Choosing_a_photo_again_after_removing_it_keeps_it()
    {
        var choice = new PhotoChoice(7, SavedAt);
        choice.Remove();
        choice.Use(Jpeg);
        Assert.False(choice.Removed);
        Assert.Same(Jpeg, choice.New);
    }
}
