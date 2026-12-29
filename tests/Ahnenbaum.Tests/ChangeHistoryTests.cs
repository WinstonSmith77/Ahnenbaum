using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class ChangeHistoryTests : IDisposable
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    // In a folder of its own, as the photo files go next to the database.
    private readonly string path = Path.Combine(Directory.CreateTempSubdirectory("ahnenbaum-undo-").FullName, "test.abdb");
    private readonly PersonService people;
    private readonly JsonDumpService dumps;
    private readonly ChangeHistory history;

    public ChangeHistoryTests()
    {
        var factory = new Factory(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options);
        using (var db = factory.CreateDbContext())
        {
            DatabaseMigrator.Migrate(db);
        }

        people = new PersonService(factory);
        dumps = new JsonDumpService(factory);
        history = new ChangeHistory(factory);
    }

    public void Dispose()
    {
        history.Dispose();
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    private Task Record(Func<Task> action, string name = "John") =>
        history.RecordAsync(ChangeHistory.EditPerson, () => Task.FromResult(name), action);

    private async Task<Person> Add(string firstName, Sex sex = Sex.Unknown, int? father = null, int? mother = null)
    {
        var p = new Person { FirstName = firstName, Sex = sex, LastNameId = await people.GetOrAddLastNameAsync("Doe"), FatherId = father, MotherId = mother };
        Assert.Null(await people.SaveAsync(p));
        return p;
    }

    /// <summary>All data including ids and photos, to compare.</summary>
    private async Task<string> State()
    {
        var all = (await people.GetAllAsync()).OrderBy(p => p.Id).Select(p => $"{p.Id} {p.FullName} {p.BirthDate} {p.FatherId} {p.MotherId}");
        var marriages = (await people.GetAllMarriagesAsync()).Select(m => $"{m.Id} {m.Person1Id} {m.Person2Id} {m.Date} {m.Divorced}");
        var names = (await people.GetLastNamesAsync()).Select(n => $"{n.Id} {n.Name}");
        return string.Join('\n', [.. all, .. marriages, .. names, .. System.Text.Encoding.UTF8.GetString(await dumps.ExportAsync())
            .Split('\n').Where(l => !l.Contains("exportedAt", StringComparison.OrdinalIgnoreCase))]);
    }

    /// <summary>Undoing must give the state of before, and redoing the one of after.</summary>
    private async Task CheckBothWays(Func<Task> action)
    {
        var before = await State();
        await Record(action);
        var after = await State();
        Assert.NotEqual(before, after);

        Assert.Null(await history.UndoAsync());
        Assert.Equal(before, await State());
        Assert.Null(await history.RedoAsync());
        Assert.Equal(after, await State());
        Assert.Null(await history.UndoAsync());
        Assert.Equal(before, await State());
    }

    [Fact]
    public async Task Brings_back_the_photos_of_a_removed_marriage()
    {
        var john = await Add("John");
        var jane = await Add("Jane");
        Assert.Null(await people.SetSpousesAsync(john.Id, [jane.Id]));
        var marriage = Assert.Single(await people.GetAllMarriagesAsync()).Id;

        await CheckBothWays(async () => Assert.Null(await people.SetMarriagePhotosAsync(marriage, [new(null, Jpeg)])));
        await CheckBothWays(() => people.DeleteMarriageAsync(marriage));
        await CheckBothWays(() => people.DeleteAsync(jane.Id));
    }

    [Fact]
    public Task A_new_person_with_a_new_last_name() => CheckBothWays(() => Add("John"));

    [Fact]
    public async Task An_edited_person()
    {
        var john = await Add("John");
        john.BirthDate = "1850";
        await CheckBothWays(() => people.SaveAsync(john));
    }

    [Fact]
    public async Task A_changed_level_of_certainty()
    {
        var john = await Add("John");
        john.FirstNameCertainties = [Certainty.SpellingDoubts];
        john.Certainty.LastName = Certainty.Doubts;
        await CheckBothWays(() => people.SaveAsync(john));
    }

    [Fact]
    public async Task A_deleted_person_gets_children_marriage_and_photo_back()
    {
        var john = await Add("John", Sex.Male);
        var jane = await Add("Jane", Sex.Female);
        await Add("Jim", Sex.Male, john.Id, jane.Id);
        await people.SaveMarriageAsync(new Marriage { Person1Id = john.Id, Person2Id = jane.Id, Date = "1875" });
        await people.SetPhotoAsync(john.Id, Jpeg);
        await people.SetPhotoAsync(jane.Id, Jpeg);

        await CheckBothWays(() => people.DeleteAsync(john.Id));

        Assert.Equal(Jpeg, (await people.GetMainPhotoAsync(john.Id))?.Data);
        Assert.Equal(Jpeg, (await people.GetMainPhotoAsync(jane.Id))?.Data);
    }

    [Fact]
    public async Task Everything_saved_with_one_press_is_one_change()
    {
        var john = await Add("John", Sex.Male);
        var other = await Add("Joan", Sex.Female);
        await people.SetSpousesAsync(john.Id, [other.Id]);
        await CheckBothWays(async () =>
        {
            // The parent gets a higher id than the child.
            var father = await Add("Otto", Sex.Male);
            var jane = await Add("Jane", Sex.Female);
            var jim = await Add("Jim");
            john.FatherId = father.Id;
            await people.SaveAsync(john);
            await people.SetPhotoAsync(john.Id, Jpeg);
            await people.SetChildrenAsync(john.Id, Sex.Male, [jim.Id]);
            await people.SetSpousesAsync(john.Id, [jane.Id]);
        });
        Assert.Null(history.NextUndo);
    }

    [Fact]
    public async Task A_replaced_and_a_removed_photo()
    {
        var john = await Add("John");
        await people.SetPhotoAsync(john.Id, Jpeg);
        await CheckBothWays(() => people.SetPhotoAsync(john.Id, [.. Jpeg, 9]));
        await CheckBothWays(() => people.SetPhotoAsync(john.Id, null));
    }

    [Fact]
    public async Task Goes_back_and_forth_step_by_step_and_a_new_change_ends_redo()
    {
        await Record(() => Add("John"), name: "John");
        await Record(() => Add("Jane"), name: "Jane");
        Assert.Equal("Jane", history.NextUndo?.Name);

        await history.UndoAsync();
        Assert.Equal(("John", "Jane"), (history.NextUndo?.Name, history.NextRedo?.Name));
        await history.UndoAsync();
        Assert.Empty(await people.GetAllAsync());
        Assert.Null(await history.UndoAsync());

        await history.RedoAsync();
        Assert.Equal(["John"], (await people.GetAllAsync()).Select(p => p.FirstName));
        await Record(() => Add("Jim"), name: "Jim");
        Assert.Null(history.NextRedo);
    }

    [Fact]
    public async Task Saving_without_a_change_is_not_remembered()
    {
        var john = await Add("John");
        await Record(() => people.SaveAsync(john));
        Assert.Null(history.NextUndo);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_was_written_before_an_error_can_be_taken_back_at_once(bool throws)
    {
        await Record(() => Add("John"));
        var john = Assert.Single(await people.GetAllAsync());
        var before = await State();
        var record = history.RecordOrRevertAsync(ChangeHistory.EditPerson, () => Task.FromResult("Jane"), async () =>
        {
            john.BirthDate = "1850";
            john.LastNameId = await people.GetOrAddLastNameAsync("Roe");
            Assert.Null(await people.SaveAsync(john));
            await Add("Jane", father: john.Id);
            return throws ? throw new IOException() : false;
        });
        if (throws)
        {
            await Assert.ThrowsAsync<IOException>(() => record);
        }
        else
        {
            await record;
        }

        Assert.Equal(before, await State());
        // The change before it is still the one to undo.
        Assert.Equal("John", history.NextUndo?.Name);
        Assert.Null(await history.UndoAsync());
        Assert.Empty(await people.GetAllAsync());
    }

    [Fact]
    public async Task What_was_written_before_an_exception_can_be_undone()
    {
        var raised = 0;
        history.Changed += () => raised++;
        await Assert.ThrowsAsync<IOException>(() => Record(async () =>
        {
            await Add("John");
            throw new IOException();
        }));
        Assert.Equal(1, raised);
        await history.UndoAsync();
        Assert.Empty(await people.GetAllAsync());
    }

    [Fact]
    public async Task Brings_back_a_name_deleted_with_the_last_person_who_had_it()
    {
        var john = await Add("John");
        await CheckBothWays(async () =>
        {
            john.LastNameId = await people.GetOrAddLastNameAsync("Roe");
            Assert.Null(await people.SaveAsync(john));
            await people.DeleteUnusedLastNamesAsync();
            Assert.Equal("Roe", Assert.Single(await people.GetLastNamesAsync()).Name);
        });
    }

    [Fact]
    public async Task Forgets_everything_only_when_all_data_was_really_replaced()
    {
        await Record(() => Add("John"));
        await history.ReplaceAllAsync(() => Task.FromResult(false));
        await Assert.ThrowsAsync<IOException>(() => history.ReplaceAllAsync(() => throw new IOException()));
        Assert.NotNull(history.NextUndo);

        // Something saved meanwhile waits until the data is replaced.
        var replaced = new TaskCompletionSource<bool>();
        var replacing = history.ReplaceAllAsync(() => replaced.Task);
        var saving = Record(() => Add("Jane"), "Jane");
        await Task.Delay(100);
        Assert.False(saving.IsCompleted);
        replaced.SetResult(true);
        await replacing;
        await saving;
        Assert.Equal("Jane", history.NextUndo?.Name);
        Assert.Null(await history.UndoAsync());
        Assert.Null(history.NextUndo);
    }

    [Fact]
    public async Task Refuses_when_the_data_was_changed_in_another_way()
    {
        var john = await Add("John");
        john.BirthDate = "1850";
        await Record(() => people.SaveAsync(john));
        john.BirthDate = "1851";
        await people.SaveAsync(john);

        Assert.Equal(ChangeHistory.Outdated, await history.UndoAsync());
        Assert.Equal("1851", (await people.FindAsync(john.Id))?.BirthDate);
        Assert.Null(history.NextUndo);
    }

    [Fact]
    public async Task Keeps_a_limited_number_of_changes_and_can_forget_them()
    {
        for (var i = 0; i <= ChangeHistory.MaxChanges; i++)
        {
            await Record(() => Add("John"));
        }

        while (history.NextUndo is not null)
        {
            Assert.Null(await history.UndoAsync());
        }

        Assert.Single(await people.GetAllAsync());
        await history.ReplaceAllAsync(() => Task.FromResult(true));
        Assert.Null(history.NextRedo);
    }

    private sealed class Factory(DbContextOptions<FamilyTreeDbContext> options) : IDbContextFactory<FamilyTreeDbContext>
    {
        public FamilyTreeDbContext CreateDbContext() => new(options);
    }
}
