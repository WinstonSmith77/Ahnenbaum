using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public sealed class DesktopAppTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-desktop").FullName;

    [Theory]
    [InlineData(true, true, 0, true, true, false)] // open, even if another process shows it
    [InlineData(false, true, 2, true, true, false)] // reload
    [InlineData(false, true, 6, true, true, true)] // browser closed
    [InlineData(false, true, 600, false, true, false)] // window still there, e.g. on an error page
    [InlineData(false, true, 10, false, false, false)] // macOS: maybe a reload
    [InlineData(false, true, 21, false, false, true)] // macOS: window closed, the browser runs on
    [InlineData(false, false, 60, true, true, false)] // slow start
    [InlineData(false, false, 121, false, false, true)] // never shown
    public void Ends_once_the_last_window_is_closed(
        bool open, bool everOpened, int quietSeconds, bool browserEnded, bool browserEndsWithWindow, bool closed) =>
        Assert.Equal(closed, DesktopApp.IsClosed((open, everOpened, TimeSpan.FromSeconds(quietSeconds)), browserEnded, browserEndsWithWindow));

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

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
