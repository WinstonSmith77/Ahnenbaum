using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>A group with the ids of its members.</summary>
public record GroupInfo(PersonGroup Group, List<int> MemberIds);

/// <summary>Groups of people and the nicknames they use for others (in a file of their own), e.g. the grandchildren call their grandfather "Opa".</summary>
public partial class GroupService(IDbContextFactory<FamilyTreeDbContext> dbFactory)
{
    /// <summary>All groups by name, with their members.</summary>
    public async Task<List<GroupInfo>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var groups = await db.Groups.AsNoTracking().ToListAsync();
        var members = (await db.GroupMembers.AsNoTracking().ToListAsync()).ToLookup(m => m.GroupId, m => m.PersonId);
        return groups
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new GroupInfo(g, members[g.Id].ToList()))
            .ToList();
    }

    public async Task<GroupInfo?> FindAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var group = await db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id);
        return group is null
            ? null
            : new GroupInfo(group, await db.GroupMembers.Where(m => m.GroupId == id).Select(m => m.PersonId).ToListAsync());
    }

    /// <summary>
    /// Everything stored that the group form writes, the name and the members, as one text; null if there is no such group.
    /// The form compares it with the one from when it was opened (see <see cref="PersonService.GetPersonStateAsync"/>).
    /// </summary>
    public async Task<string?> GetStateAsync(int id) =>
        await FindAsync(id) is { } found ? $"{string.Join(',', found.MemberIds.Order())} {found.Group.Name}" : null;

    /// <summary>
    /// Creates or renames the group and makes exactly the given people its members.
    /// Returns an error message, or null on success; a new group gets its id.
    /// </summary>
    public async Task<string?> SaveAsync(PersonGroup group, IReadOnlyCollection<int> memberIds)
    {
        var name = string.Join(' ', (group.Name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length == 0)
        {
            return "Please enter a name for the group.";
        }

        if (name.Length > PersonGroup.MaxNameLength)
        {
            return "The name of the group is too long (at most 100 characters).";
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        // Compared here: the database ignores the case of A to Z only, but an import that of all letters.
        var others = await db.Groups.Where(g => g.Id != group.Id).Select(g => g.Name).ToListAsync();
        if (others.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return "A group with this name already exists.";
        }

        var ids = memberIds.Distinct().ToList();
        if (await db.People.CountAsync(p => ids.Contains(p.Id)) != ids.Count)
        {
            return "A selected member no longer exists.";
        }

        if (await FindMemberConflictAsync(group.Id, ids) is not null)
        {
            return "A new member would see two different nicknames for the same person.";
        }

        var stored = group.Id == 0 ? null : await db.Groups.FirstOrDefaultAsync(g => g.Id == group.Id);
        if (group.Id != 0 && stored is null)
        {
            return "This group does not exist.";
        }

        if (stored is null)
        {
            db.Groups.Add(stored = new PersonGroup());
        }

        stored.Name = name;
        // Saved in two steps, as a new group gets its id in the first one.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.SaveChangesAsync();

        var members = await db.GroupMembers.Where(m => m.GroupId == stored.Id).ToListAsync();
        db.GroupMembers.RemoveRange(members.Where(m => !ids.Contains(m.PersonId)));
        db.GroupMembers.AddRange(ids.Where(id => members.All(m => m.PersonId != id))
            .Select(id => new GroupMember { GroupId = stored.Id, PersonId = id }));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        group.Id = stored.Id;
        return null;
    }

    /// <summary>Deletes the group with its memberships and nicknames.</summary>
    public async Task DeleteAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Nicknames.Where(n => n.GroupId == id).ExecuteDeleteAsync();
        await db.GroupMembers.Where(m => m.GroupId == id).ExecuteDeleteAsync();
        await db.Groups.Where(g => g.Id == id).ExecuteDeleteAsync();
        await transaction.CommitAsync();
    }

    /// <summary>The groups the person belongs to, by name.</summary>
    public async Task<List<PersonGroup>> GetGroupsOfPersonAsync(int personId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return (await db.GroupMembers.AsNoTracking().Include(m => m.Group).Where(m => m.PersonId == personId).ToListAsync())
            .Select(m => m.Group!)
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
