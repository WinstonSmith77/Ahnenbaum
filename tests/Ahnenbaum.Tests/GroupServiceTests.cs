using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public sealed class GroupServiceTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-groups-").FullName;
    private readonly (PersonService People, GroupService Groups, JsonDumpService Dumps, ChangeHistory History) db;

    public GroupServiceTests() => db = Open("groups.abdb");

    public void Dispose()
    {
        db.History.Dispose();
        Directory.Delete(directory, recursive: true);
    }

    private (PersonService People, GroupService Groups, JsonDumpService Dumps, ChangeHistory History) Open(string file)
    {
        var factory = TestFactory.Migrated(Path.Combine(directory, file));
        return (new PersonService(factory), new GroupService(factory), new JsonDumpService(factory), new ChangeHistory(factory));
    }

    private static async Task<Person> Add(PersonService people, string firstName)
    {
        var p = new Person { FirstName = firstName, LastNameId = await people.GetOrAddLastNameAsync("Doe") };
        Assert.Null(await people.SaveAsync(p));
        return p;
    }

    /// <summary>A grandfather called "Opa" by the group "Kids" with two members.</summary>
    private async Task<(Person Grandpa, Person Anna, Person Ben, PersonGroup Kids)> Family()
    {
        var grandpa = await Add(db.People, "Hans");
        var anna = await Add(db.People, "Anna");
        var ben = await Add(db.People, "Ben");
        var kids = new PersonGroup { Name = "  Kids " };
        Assert.Null(await db.Groups.SaveAsync(kids, [anna.Id, ben.Id]));
        Assert.Null(await db.Groups.SetNicknamesAsync(grandpa.Id, new Dictionary<int, string?> { [kids.Id] = " Opa " }));
        return (grandpa, anna, ben, kids);
    }

    [Fact]
    public async Task The_state_of_a_group_changes_with_its_name_and_members()
    {
        var (_, anna, ben, kids) = await Family();
        var state = await db.Groups.GetStateAsync(kids.Id);
        Assert.NotNull(state);
        Assert.Null(await db.Groups.SaveAsync(kids, [ben.Id, anna.Id]));
        Assert.Equal(state, await db.Groups.GetStateAsync(kids.Id));

        Assert.Null(await db.Groups.SaveAsync(kids, [anna.Id]));
        var fewer = await db.Groups.GetStateAsync(kids.Id);
        Assert.NotEqual(state, fewer);
        Assert.Null(await db.Groups.SaveAsync(new PersonGroup { Id = kids.Id, Name = "Grandchildren" }, [anna.Id]));
        Assert.NotEqual(fewer, await db.Groups.GetStateAsync(kids.Id));
        Assert.Null(await db.Groups.GetStateAsync(999));
    }

    [Fact]
    public async Task Saves_groups_with_members_and_nicknames()
    {
        var (grandpa, anna, ben, kids) = await Family();

        var group = Assert.Single(await db.Groups.GetAllAsync());
        Assert.Equal("Kids", group.Group.Name);
        Assert.Equal([anna.Id, ben.Id], group.MemberIds.Order());
        var nicknames = Assert.Single(await db.Groups.GetAllNicknamesAsync());
        Assert.Equal(kids.Id, nicknames.Key);
        Assert.Equal("Opa", nicknames.Value[grandpa.Id]);
        Assert.Equal("Opa", Assert.Single(await db.Groups.GetNicknamesWithGroupsAsync(grandpa.Id)).Name);
        Assert.Equal("Kids", Assert.Single(await db.Groups.GetGroupsOfPersonAsync(anna.Id)).Name);
    }

    [Fact]
    public async Task Members_of_groups_call_others_by_their_nicknames()
    {
        var (grandpa, anna, _, kids) = await Family();
        var family = new PersonGroup { Name = "Family" };
        Assert.Null(await db.Groups.SaveAsync(family, []));
        Assert.Null(await db.Groups.SetNicknamesAsync(grandpa.Id, new Dictionary<int, string?> { [kids.Id] = "Opa", [family.Id] = "Hansi" }));
        Assert.Equal(new MemberNicknameConflict("Anna Doe", "Hans Doe", "Hansi", "Kids", "Opa"),
            await db.Groups.FindMemberConflictAsync(family.Id, [anna.Id]));
        Assert.Equal("A new member would see two different nicknames for the same person.", await db.Groups.SaveAsync(family, [anna.Id]));
        Assert.Equal("Opa", (await db.Groups.GetNicknamesUsedByAsync(anna.Id))[grandpa.Id]);

        // Older data may already hold such a conflict: it is still shown with both nicknames.
        using (var context = new TestFactory(Path.Combine(directory, "groups.abdb")).CreateDbContext())
        {
            context.GroupMembers.Add(new GroupMember { GroupId = family.Id, PersonId = anna.Id });
            await context.SaveChangesAsync();
        }

        Assert.Null(await db.Groups.SaveAsync(family, [anna.Id])); // members already in the group are not checked

        Assert.Equal("Hansi / Opa", (await db.Groups.GetNicknamesUsedByAsync(anna.Id))[grandpa.Id]);
        Assert.Empty(await db.Groups.GetNicknamesUsedByAsync(grandpa.Id));
    }

    [Fact]
    public async Task Refuses_different_nicknames_from_groups_with_a_member_in_common()
    {
        var (grandpa, _, ben, kids) = await Family();
        var family = new PersonGroup { Name = "Family" };
        Assert.Null(await db.Groups.SaveAsync(family, [ben.Id]));
        var friends = new PersonGroup { Name = "Friends" };
        Assert.Null(await db.Groups.SaveAsync(friends, [grandpa.Id]));

        var different = new Dictionary<int, string?> { [kids.Id] = "Opa", [family.Id] = "Hansi" };
        Assert.Equal(new NicknameConflict("Family", "Kids", "Ben Doe"), await db.Groups.FindNicknameConflictAsync(different));
        Assert.Equal("Two groups with a member in common would call this person by different nicknames.",
            await db.Groups.SetNicknamesAsync(grandpa.Id, different));
        Assert.Equal("Opa", (await db.Groups.GetNicknamesOfPersonAsync(grandpa.Id))[kids.Id]);

        Assert.Null(await db.Groups.FindNicknameConflictAsync(new Dictionary<int, string?> { [kids.Id] = "Opa", [family.Id] = "OPA " }));
        Assert.Null(await db.Groups.FindNicknameConflictAsync(new Dictionary<int, string?> { [kids.Id] = "Opa", [family.Id] = " " }));
        Assert.Null(await db.Groups.FindNicknameConflictAsync(new Dictionary<int, string?> { [kids.Id] = "Opa", [friends.Id] = "Hansi" }));
        Assert.Null(await db.Groups.FindMemberConflictAsync(kids.Id, [grandpa.Id, ben.Id])); // Family has no nickname for Hans
    }

    [Fact]
    public async Task Changes_members_and_removes_empty_nicknames()
    {
        var (grandpa, anna, _, kids) = await Family();

        Assert.Null(await db.Groups.SaveAsync(kids, [anna.Id]));
        Assert.Null(await db.Groups.SetNicknamesAsync(grandpa.Id, new Dictionary<int, string?> { [kids.Id] = " " }));

        Assert.Equal([anna.Id], Assert.Single(await db.Groups.GetAllAsync()).MemberIds);
        Assert.Empty(await db.Groups.GetNicknamesOfPersonAsync(grandpa.Id));
    }

    [Fact]
    public async Task Refuses_names_that_are_empty_or_taken()
    {
        await Family();

        Assert.Equal("Please enter a name for the group.", await db.Groups.SaveAsync(new PersonGroup { Name = " " }, []));
        Assert.Equal("A group with this name already exists.", await db.Groups.SaveAsync(new PersonGroup { Name = "KIDS" }, []));
        Assert.Null(await db.Groups.SaveAsync(new PersonGroup { Name = "Ärzte" }, []));
        Assert.Equal("A group with this name already exists.", await db.Groups.SaveAsync(new PersonGroup { Name = "ärzte" }, []));
        Assert.Equal("The name of the group is too long (at most 100 characters).", await db.Groups.SaveAsync(new PersonGroup { Name = new string('x', PersonGroup.MaxNameLength + 1) }, []));
        Assert.Equal("A selected member no longer exists.", await db.Groups.SaveAsync(new PersonGroup { Name = "Friends" }, [999]));
    }

    [Fact]
    public async Task Refuses_nicknames_that_are_too_long_and_what_was_deleted_in_another_tab()
    {
        var (grandpa, anna, _, kids) = await Family();

        Assert.Equal("A nickname is too long (at most 100 characters).",
            await db.Groups.SetNicknamesAsync(grandpa.Id, new Dictionary<int, string?> { [kids.Id] = new string('x', Nickname.MaxLength + 1) }));
        await db.Groups.DeleteAsync(kids.Id);
        Assert.Equal("This group does not exist.", await db.Groups.SaveAsync(kids, [anna.Id]));
        Assert.Equal("A group no longer exists.", await db.Groups.SetNicknamesAsync(grandpa.Id, new Dictionary<int, string?> { [kids.Id] = "Opa" }));
        Assert.Empty(await db.Groups.GetAllAsync());
    }

    [Fact]
    public async Task Deleting_a_person_or_group_deletes_their_memberships_and_nicknames()
    {
        var (grandpa, anna, _, kids) = await Family();

        await db.People.DeleteAsync(anna.Id);
        Assert.DoesNotContain(anna.Id, Assert.Single(await db.Groups.GetAllAsync()).MemberIds);

        await db.Groups.DeleteAsync(kids.Id);
        Assert.Empty(await db.Groups.GetAllAsync());
        Assert.Empty(await db.Groups.GetNicknamesOfPersonAsync(grandpa.Id));
    }

    [Fact]
    public async Task Export_and_import_keep_groups_and_nicknames()
    {
        await Family();
        Assert.Null(await db.Groups.SaveAsync(new PersonGroup { Name = "Empty" }, []));
        var target = Open("target.abdb");
        target.History.Dispose();

        var (dump, error) = await JsonDumpService.ReadAsync(new MemoryStream(await db.Dumps.ExportAsync()));
        Assert.Null(error);
        await target.Dumps.ImportAsync(dump!);

        var people = (await target.People.GetAllAsync()).ToDictionary(p => p.FirstName, p => p.Id);
        var groups = (await target.Groups.GetAllAsync()).ToDictionary(g => g.Group.Name);
        Assert.Equal(["Empty", "Kids"], groups.Keys.Order());
        Assert.Equal([people["Anna"], people["Ben"]], groups["Kids"].MemberIds.Order());
        Assert.Equal("Opa", (await target.Groups.GetAllNicknamesAsync())[groups["Kids"].Group.Id][people["Hans"]]);
    }

    [Fact]
    public async Task Refuses_dumps_with_a_group_twice()
    {
        var (_, error) = await JsonDumpService.ReadAsync(new MemoryStream(
            """{"format":"ahnenbaum","version":5,"people":[{"firstNames":["Jane"],"groups":["Kids","kids"]}]}"""u8.ToArray()));
        Assert.NotNull(error);
    }

    [Fact]
    public async Task Undo_takes_back_a_new_group()
    {
        var anna = await Add(db.People, "Anna");
        await db.History.RecordAsync(ChangeHistory.AddGroup, () => Task.FromResult("Kids"),
            () => db.Groups.SaveAsync(new PersonGroup { Name = "Kids" }, [anna.Id]));

        Assert.Null(await db.History.UndoAsync());
        Assert.Empty(await db.Groups.GetAllAsync());

        Assert.Null(await db.History.RedoAsync());
        Assert.Equal([anna.Id], Assert.Single(await db.Groups.GetAllAsync()).MemberIds);
    }
}
