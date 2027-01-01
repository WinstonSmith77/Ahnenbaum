using Ahnenbaum.Web.Components;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public sealed class PhotoChoiceTests
{
    private static readonly DateTime SavedAt = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

    private static PhotoChoice WithSaved(params int[] ids) => new(ids.Select(id => new PhotoInfo(id, 1, SavedAt.AddTicks(id), null)));

    [Fact]
    public void Lists_the_saved_photos_and_new_ones_after_them()
    {
        var choice = WithSaved(7, 8);
        Assert.Equal([$"photos/7?v={SavedAt.Ticks + 7}", $"photos/8?v={SavedAt.Ticks + 8}"], choice.Items.Select(i => i.Source));

        choice.Add(TestJpeg.Small);

        Assert.Equal([7, 8, null], choice.Items.Select(i => i.SavedId));
        Assert.StartsWith("data:image/jpeg;base64,", choice.Items[2].Source, StringComparison.Ordinal);
        Assert.Same(TestJpeg.Small, choice.Items[2].Data);
    }

    [Fact]
    public void Is_unfinished_while_files_are_read_or_photos_undecided()
    {
        var choice = WithSaved(7);
        var before = choice.State;
        Assert.Null(choice.Unfinished);

        choice.StartReading();
        choice.StartReading();
        choice.StopReading();
        Assert.Equal("Please wait until the photos are loaded, then save again.", choice.Unfinished);
        Assert.NotEqual(before, choice.State);

        choice.StopReading();
        Assert.Null(choice.Unfinished);
        Assert.Equal(before, choice.State);

        choice.Hold(TestJpeg.Small);
        Assert.Equal("Please decide first whether to use the photos without a date.", choice.Unfinished);
    }

    [Fact]
    public void Removes_reorders_and_makes_a_photo_the_main_one()
    {
        var choice = WithSaved(7, 8, 9);
        var before = choice.State;

        choice.MakeMain(choice.Items[2]);
        Assert.Equal([9, 7, 8], choice.Items.Select(i => i.SavedId));
        Assert.NotEqual(before, choice.State);

        choice.Move(choice.Items[0], 1);
        Assert.Equal([7, 9, 8], choice.Items.Select(i => i.SavedId));
        choice.Move(choice.Items[0], -1);
        Assert.Equal([7, 9, 8], choice.Items.Select(i => i.SavedId));

        choice.Move(choice.Items[1], 1);
        Assert.Equal(before, choice.State);

        choice.Remove(choice.Items[1]);
        Assert.Equal([7, 9], choice.Items.Select(i => i.SavedId));
    }

    [Fact]
    public void An_undated_photo_is_shown_but_only_used_when_decided()
    {
        var choice = WithSaved(7);
        var before = choice.State;

        choice.Hold(TestJpeg.Small);
        var pending = Assert.Single(choice.Undated);
        Assert.StartsWith("data:", pending.Source, StringComparison.Ordinal);
        Assert.Single(choice.Items);
        Assert.NotEqual(before, choice.State);

        choice.DropUndated(pending);
        Assert.Empty(choice.Undated);
        Assert.Equal(before, choice.State);

        choice.Hold(TestJpeg.Small);
        choice.Hold(TestJpeg.Small);
        choice.UseUndated(choice.Undated[0]);
        Assert.Single(choice.Undated);
        Assert.Same(TestJpeg.Small, choice.Items[1].Data);
    }

    [Fact]
    public void Only_a_new_photo_above_the_limit_is_marked_as_large()
    {
        var choice = WithSaved(7);
        choice.Add([.. TestJpeg.Small, .. new byte[PersonService.LargePhotoBytes - TestJpeg.Small.Length]]);
        choice.Add([.. TestJpeg.Small, .. new byte[PersonService.LargePhotoBytes]]);

        Assert.Equal([false, false, true], choice.Items.Select(i => i.IsLarge));
    }

    [Fact]
    public void Takes_a_typed_date_and_refuses_one_that_is_none()
    {
        var choice = new PhotoChoice([new PhotoInfo(1, 1, DateTime.UtcNow, null, Date: "ABT 1987")]);
        var item = Assert.Single(choice.Items);
        Assert.Equal("ABT 1987", item.NewDate);
        var state = choice.State;

        item.Date = "July 1987";
        Assert.Equal("JUL 1987", item.NewDate);
        Assert.NotEqual(state, choice.State);
        Assert.Null(choice.Unfinished);

        item.Date = "sometime";
        Assert.NotNull(choice.Unfinished);

        item.Date = "";
        Assert.Null(item.NewDate);
        Assert.Null(choice.Unfinished);
    }

    [Fact]
    public void New_photos_are_told_apart_in_the_state()
    {
        var choice = WithSaved();
        choice.Add(TestJpeg.Small);
        var one = choice.State;
        choice.Remove(choice.Items[0]);
        choice.Add(TestJpeg.Small);

        Assert.NotEqual(one, choice.State);
    }
}
