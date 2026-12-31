using Ahnenbaum.Web.Components;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

/// <summary>Small classes without a file of tests of their own.</summary>
public sealed class SmallPartsTests
{
    [Theory]
    [InlineData("gothic", "gothic")]
    [InlineData("rainbow", "rainbow")]
    [InlineData("standard", "standard")]
    [InlineData("modern", "standard")] // its name up to 0.0.166
    [InlineData("\"><script>", "standard")]
    [InlineData(null, "standard")]
    public void Only_a_known_style_comes_from_the_cookie(string? cookie, string expected) => Assert.Equal(expected, UiStyle.FromCookie(cookie));

    [Fact]
    public void Pending_input_tells_only_of_changes()
    {
        var (pending, raised, a, b) = (new PendingInput(), 0, new object(), new object());
        pending.Changed += () => raised++;

        pending.Set(a, false);
        Assert.Equal((false, 0), (pending.Any, raised));
        pending.Set(a, true);
        pending.Set(a, true);
        pending.Set(b, true);
        pending.Set(a, false);
        Assert.Equal((true, 3), (pending.Any, raised));
        pending.Set(b, false);
        Assert.Equal((false, 4), (pending.Any, raised));
    }

    [Fact]
    public void Tells_errors_of_the_disk_and_the_database_from_mistakes_in_the_code()
    {
        Assert.All(new Exception[] { new IOException(), new UnauthorizedAccessException(), new SqliteException("full", 13), new DbUpdateException() }, e => Assert.True(StorageFailure.Is(e)));
        Assert.All(new Exception[] { new InvalidOperationException(), new ArgumentException("made up") }, e => Assert.False(StorageFailure.Is(e)));
    }

    [Fact]
    public void The_least_certain_level_counts()
    {
        Assert.Equal(Certainty.Doubts, CertaintyText.Lowest(Certainty.SpellingDoubts, Certainty.Doubts, Certainty.Sure));
        Assert.Equal(Certainty.Sure, CertaintyText.Lowest());
        Assert.Equal(["", "spelling-doubts", "doubts"], Enum.GetValues<Certainty>().Select(CertaintyText.CssClass));
        Assert.Equal(3, Enum.GetValues<Certainty>().Select(CertaintyText.Sign).Distinct().Count());
    }
}
