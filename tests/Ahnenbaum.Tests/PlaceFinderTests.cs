using System.Net;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class PlaceFinderTests : IDisposable
{
    private readonly string path = Path.Combine(Directory.CreateTempSubdirectory("ahnenbaum-test-").FullName, "test.abdb");
    private readonly TestFactory factory;
    private readonly Answers answers = new();
    private readonly HttpClient http;
    private readonly PlaceFinder finder;

    public PlaceFinderTests()
    {
        factory = TestFactory.Migrated(path);
        http = new HttpClient(answers);
        finder = new PlaceFinder(factory, http, "http://places.invalid/search", TimeSpan.Zero);
    }

    public void Dispose()
    {
        finder.Dispose();
        http.Dispose();
        answers.Dispose();
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    [Fact]
    public async Task Looks_a_place_up_once_and_sends_only_its_name()
    {
        answers.Next = """[{"lat":"39.8","lon":"-89.6","name":"Springfield"}]""";

        var found = await finder.FindAsync("Spring field & Co", "de");
        await finder.FindAsync("Spring field & Co", "de");

        Assert.Equal((39.8, -89.6), (found.Latitude, found.Longitude));
        Assert.Equal(["http://places.invalid/search?format=jsonv2&limit=1&q=Spring%20field%20%26%20Co"], answers.Asked);
    }

    [Fact]
    public async Task Remembers_that_a_place_was_not_found_until_it_is_set()
    {
        answers.Next = "[]";

        Assert.Null((await finder.FindAsync("Nowhere", "en")).Latitude);
        await finder.FindAsync("Nowhere", "en");
        Assert.Single(answers.Asked);

        await finder.SetAsync("Nowhere", 1.5, -2.5);
        var set = Assert.Single(await finder.GetAllAsync()).Value;
        Assert.Equal((1.5, -2.5), (set.Latitude, set.Longitude));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "[]")]
    [InlineData(HttpStatusCode.OK, "<html>Please log in</html>")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """[{"lat":"north","lon":"1"}]""")]
    public async Task Keeps_nothing_without_a_usable_answer(HttpStatusCode status, string body)
    {
        (answers.Status, answers.Next) = (status, body);

        await Assert.ThrowsAsync<HttpRequestException>(() => finder.FindAsync("Springfield", "en"));
        Assert.Empty(await finder.GetAllAsync());
    }

    [Fact]
    public async Task Keeps_nothing_without_an_answer_in_time()
    {
        answers.Never = true;
        http.Timeout = TimeSpan.FromMilliseconds(50);

        await Assert.ThrowsAsync<HttpRequestException>(() => finder.FindAsync("Springfield", "en"));
        Assert.Empty(await finder.GetAllAsync());
    }

    [Fact]
    public async Task Gives_a_position_that_cannot_be_stored_and_looks_it_up_again_later()
    {
        // As on a full disk.
        await using (var db = factory.CreateDbContext())
        {
            await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER Full BEFORE INSERT ON PlacePositions BEGIN SELECT RAISE(ABORT, 'full'); END");
        }

        answers.Next = """[{"lat":"39.8","lon":"-89.6"}]""";

        Assert.Equal(39.8, (await finder.FindAsync("Springfield", "en")).Latitude);
        Assert.Empty(await finder.GetAllAsync());
        await finder.FindAsync("Springfield", "en");
        Assert.Equal(2, answers.Asked.Count);
    }

    [Fact]
    public async Task Setting_a_position_can_be_undone()
    {
        using var history = new ChangeHistory(factory);
        answers.Next = """[{"lat":"39.8","lon":"-89.6"}]""";
        await finder.FindAsync("Springfield", "en");

        await history.RecordAsync(ChangeHistory.MovePlace, () => Task.FromResult("Springfield"), () => finder.SetAsync("Springfield", 1, 2));
        Assert.Equal(new ChangeInfo(ChangeHistory.MovePlace, "Springfield"), history.NextUndo);
        Assert.Null(await history.UndoAsync());

        Assert.Equal(39.8, (await finder.GetAllAsync())["Springfield"].Latitude);
    }

    [Fact]
    public async Task Takes_a_position_that_was_stored_during_the_search()
    {
        // E.g. by restoring a backup in another tab.
        answers.Next = """[{"lat":"39.8","lon":"-89.6"}]""";
        answers.Meanwhile = async () =>
        {
            await using var db = factory.CreateDbContext();
            db.PlacePositions.Add(new PlacePosition { Name = "Springfield", Latitude = 1, Longitude = 2 });
            await db.SaveChangesAsync();
        };

        Assert.Equal(1, (await finder.FindAsync("Springfield", "en")).Latitude);
        Assert.Equal(1, Assert.Single(await finder.GetAllAsync()).Value.Latitude);
    }

    [Fact]
    public async Task A_place_found_while_something_is_saved_is_no_part_of_that_change()
    {
        // The map is open in another tab.
        using var history = new ChangeHistory(factory);
        var people = new PersonService(factory);
        answers.Next = """[{"lat":"39.8","lon":"-89.6"}]""";
        await history.RecordAsync(ChangeHistory.AddPerson, () => Task.FromResult("Anna"), async () =>
        {
            Assert.Null(await people.SaveAsync(new Person { FirstName = "Anna" }));
            await finder.FindAsync("Springfield", "en");
        });

        Assert.Null(await history.UndoAsync());
        await finder.FindAsync("Springfield", "en");
        Assert.Null(await history.RedoAsync());

        Assert.Equal("Anna", Assert.Single(await people.GetAllAsync()).FirstName);
        Assert.Single(answers.Asked);
    }

    private sealed class Answers : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Next { get; set; } = "";
        public bool Never { get; set; }

        /// <summary>What happens before the answer arrives.</summary>
        public Func<Task> Meanwhile { get; set; } = () => Task.CompletedTask;
        public List<string> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.AbsoluteUri);
            if (Never)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            await Meanwhile();
            return new HttpResponseMessage(Status) { Content = new StringContent(Next) };
        }
    }
}
