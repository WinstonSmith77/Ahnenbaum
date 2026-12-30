using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public sealed class FirstStartTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-first-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void Asks_without_a_folder_until_it_is_answered()
    {
        var missing = Path.Combine(directory, "missing");
        var start = FirstStart.Of(missing);

        Assert.True(start.IsAsking);
        Assert.False(Directory.Exists(missing));
        start.Answered();
        Assert.False(start.IsAsking);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(".DS_Store", true)]
    [InlineData("ahnenbaum.abdb", false)]
    [InlineData("ahnenbaum.db", false)]
    [InlineData("ahnenbaum.before-Import-2026-12-21-153000.abdb", false)]
    public void Asks_only_if_the_folder_holds_nothing(string? file, bool asks)
    {
        if (file is not null)
        {
            File.WriteAllText(Path.Combine(directory, file), "");
        }

        Assert.Equal(asks, FirstStart.Of(directory).IsAsking);
    }

    [Fact]
    public void Does_not_ask_if_only_photos_are_left()
    {
        Directory.CreateDirectory(Path.Combine(directory, "images"));

        Assert.False(FirstStart.Of(directory).IsAsking);
    }
}
