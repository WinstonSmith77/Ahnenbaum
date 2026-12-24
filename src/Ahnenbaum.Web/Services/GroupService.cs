using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>A group with the ids of its members.</summary>
public record GroupInfo(PersonGroup Group, List<int> MemberIds);

/// <summary>What the members of a group call someone.</summary>
public record GroupNickname(PersonGroup Group, string Name);

/// <summary>Groups of people and the nicknames they use for others, e.g. the grandchildren call their grandfather "Opa".</summary>
public class GroupService(IDbContextFactory<FamilyTreeDbContext> dbFactory)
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
        if (await db.Groups.AnyAsync(g => g.Id != group.Id && g.Name == name))
        {
            return "A group with this name already exists.";
        }

        var ids = memberIds.Distinct().ToList();
        if (await db.People.CountAsync(p => ids.Contains(p.Id)) != ids.Count)
        {
            return "A selected member no longer exists.";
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
        await db.SaveChangesAsync();

        var members = await db.GroupMembers.Where(m => m.GroupId == stored.Id).ToListAsync();
        db.GroupMembers.RemoveRange(members.Where(m => !ids.Contains(m.PersonId)));
        db.GroupMembers.AddRange(ids.Where(id => members.All(m => m.PersonId != id))
            .Select(id => new GroupMember { GroupId = stored.Id, PersonId = id }));
        await db.SaveChangesAsync();
        group.Id = stored.Id;
        return null;
    }

    /// <summary>Deletes the group with its memberships and nicknames.</summary>
    public async Task DeleteAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Nicknames.Where(n => n.GroupId == id).ExecuteDeleteAsync();
        await db.GroupMembers.Where(m => m.GroupId == id).ExecuteDeleteAsync();
        await db.Groups.Where(g => g.Id == id).ExecuteDeleteAsync();
    }

    /// <summary>The nicknames of a person, by group id.</summary>
    public async Task<Dictionary<int, string>> GetNicknamesOfPersonAsync(int personId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Nicknames.Where(n => n.PersonId == personId).ToDictionaryAsync(n => n.GroupId, n => n.Name);
    }

    /// <summary>The nicknames of a person with their groups, by the name of the group.</summary>
    public async Task<List<GroupNickname>> GetNicknamesWithGroupsAsync(int personId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return (await db.Nicknames.AsNoTracking().Include(n => n.Group).Where(n => n.PersonId == personId).ToListAsync())
            .Select(n => new GroupNickname(n.Group!, n.Name))
            .OrderBy(n => n.Group.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>What the members of the group call each person, by person id.</summary>
    public async Task<Dictionary<int, string>> GetNicknamesOfGroupAsync(int groupId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Nicknames.Where(n => n.GroupId == groupId).ToDictionaryAsync(n => n.PersonId, n => n.Name);
    }

    /// <summary>
    /// What <paramref name="personId"/> calls others, by their person id: the nicknames used by the groups the person belongs to.
    /// Where these groups use different ones for someone, they are joined, e.g. "Opa / Grandpa".
    /// </summary>
    public async Task<Dictionary<int, string>> GetNicknamesUsedByAsync(int personId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var groups = db.GroupMembers.Where(m => m.PersonId == personId).Select(m => m.GroupId);
        var nicknames = await db.Nicknames.Include(n => n.Group).Where(n => groups.Contains(n.GroupId)).ToListAsync();
        return nicknames
            .GroupBy(n => n.PersonId)
            .ToDictionary(g => g.Key, g => string.Join(" / ", g
                .OrderBy(n => n.Group!.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(n => n.Name)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)));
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

    /// <summary>
    /// Sets the person's nicknames, by group id: an empty one is removed, groups left out stay as they are.
    /// Returns an error message, or null on success.
    /// </summary>
    public async Task<string?> SetNicknamesAsync(int personId, IReadOnlyDictionary<int, string?> nicknames)
    {
        var cleaned = nicknames.ToDictionary(n => n.Key, n => string.IsNullOrWhiteSpace(n.Value) ? null : n.Value.Trim());
        if (cleaned.Values.Any(n => n?.Length > Nickname.MaxLength))
        {
            return "A nickname is too long (at most 100 characters).";
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var groupIds = cleaned.Keys.ToList();
        if (await db.Groups.CountAsync(g => groupIds.Contains(g.Id)) != groupIds.Count)
        {
            return "A group no longer exists.";
        }

        var stored = await db.Nicknames.Where(n => n.PersonId == personId && groupIds.Contains(n.GroupId)).ToListAsync();
        foreach (var (groupId, name) in cleaned)
        {
            var existing = stored.FirstOrDefault(n => n.GroupId == groupId);
            if (name is null)
            {
                if (existing is not null)
                {
                    db.Nicknames.Remove(existing);
                }
            }
            else if (existing is null)
            {
                db.Nicknames.Add(new Nickname { GroupId = groupId, PersonId = personId, Name = name });
            }
            else
            {
                existing.Name = name;
            }
        }

        await db.SaveChangesAsync();
        return null;
    }
}
