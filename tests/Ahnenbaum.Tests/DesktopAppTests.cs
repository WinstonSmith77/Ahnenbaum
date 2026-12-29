using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public sealed class DesktopAppTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-desktop").FullName;

    [Fact]
    public async Task A_second_start_finds_the_address_of_the_first()
    {
        using var first = new DesktopFolder(directory);
        using var second = new DesktopFolder(directory);
        Assert.True(first.IsFirst);
        Assert.False(second.IsFirst);
        Assert.Null(await second.ReadUrlAsync(TimeSpan.Zero));

        first.WriteUrl("http://127.0.0.1:1234");
        Assert.Equal("http://127.0.0.1:1234", await second.ReadUrlAsync(TimeSpan.Zero));
    }

    [Fact]
    public void After_the_end_the_next_start_is_the_first_again()
    {
        new DesktopFolder(directory).Dispose();
        using var next = new DesktopFolder(directory);
        Assert.True(next.IsFirst);
    }

    [Fact]
    public async Task A_second_start_waits_for_the_address_also_before_there_is_a_file()
    {
        using var first = new DesktopFolder(directory);
        using var second = new DesktopFolder(directory);
        // As if the first one had only just started: it holds the lock, but has not made the file yet.
        var file = Path.Combine(directory, "running.txt");
        File.Move(file, file + ".later");
        Assert.Null(await second.ReadUrlAsync(TimeSpan.Zero));

        var reading = second.ReadUrlAsync(TimeSpan.FromSeconds(20));
        first.WriteUrl("http://127.0.0.1:1234");
        File.Move(file + ".later", file);
        Assert.Equal("http://127.0.0.1:1234", await reading);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
