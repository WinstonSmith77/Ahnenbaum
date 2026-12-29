using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>What the members of a group call someone.</summary>
public record GroupNickname(PersonGroup Group, string Name);

/// <summary>Two groups that would call a person by different nicknames, and someone who belongs to both.</summary>
public record NicknameConflict(string Group1, string Group2, string Member);

/// <summary>A new member of a group who would see two nicknames for someone: the group's own and that of another group of the member.</summary>
public record MemberNicknameConflict(string Member, string Person, string Nickname, string OtherGroup, string OtherNickname);

/// <summary>The nicknames.</summary>
public partial class GroupService
{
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

    /// <summary>What the members of each group call each person: by group id, then by person id. Groups without nicknames are left out.</summary>
    public async Task<Dictionary<int, Dictionary<int, string>>> GetAllNicknamesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return (await db.Nicknames.AsNoTracking().ToListAsync())
            .GroupBy(n => n.GroupId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(n => n.PersonId, n => n.Name));
    }

    /// <summary>
    /// What <paramref name="personId"/> calls others, by their person id: the nicknames used by the groups the person belongs to.
    /// Where these groups use different ones for someone, they are joined, e.g. "Opa / Grandpa".
    /// </summary>
    public async Task<Dictionary<int, string>> GetNicknamesUsedByAsync(int personId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var groups = db.GroupMembers.Where(m => m.PersonId == personId).Select(m => m.GroupId);
        var nicknames = await db.Nicknames.AsNoTracking().Include(n => n.Group).Where(n => groups.Contains(n.GroupId)).ToListAsync();
        return nicknames
            .GroupBy(n => n.PersonId)
            .ToDictionary(g => g.Key, g => string.Join(" / ", g
                .OrderBy(n => n.Group!.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(n => n.Name)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)));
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

        if (await FindNicknameConflictAsync(cleaned) is not null)
        {
            return "Two groups with a member in common would call this person by different nicknames.";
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

    /// <summary>
    /// Finds two groups that would call the person by different nicknames (given by group id) although someone belongs to both,
    /// so that this member would see both. The same nickname, ignoring case, is no conflict. Returns null if there is none.
    /// </summary>
    public async Task<NicknameConflict?> FindNicknameConflictAsync(IReadOnlyDictionary<int, string?> nicknames)
    {
        var named = nicknames
            .Where(n => !string.IsNullOrWhiteSpace(n.Value))
            .ToDictionary(n => n.Key, n => n.Value!.Trim());
        if (named.Count < 2)
        {
            return null;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var groupIds = named.Keys.ToList();
        var groupNames = await db.Groups.Where(g => groupIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id, g => g.Name);
        var members = await db.GroupMembers.Where(m => groupIds.Contains(m.GroupId)).ToListAsync();
        foreach (var shared in members.GroupBy(m => m.PersonId).Where(g => g.Count() > 1).OrderBy(g => g.Key))
        {
            var groups = shared
                .Select(m => m.GroupId)
                .Where(groupNames.ContainsKey)
                .OrderBy(id => groupNames[id], StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            foreach (var first in groups)
            {
                var second = groups.FirstOrDefault(id => !StringComparer.CurrentCultureIgnoreCase.Equals(named[id], named[first]));
                if (second != 0)
                {
                    var member = await db.People.AsNoTracking().Include(p => p.LastName).FirstAsync(p => p.Id == shared.Key);
                    var (a, b) = StringComparer.CurrentCultureIgnoreCase.Compare(groupNames[first], groupNames[second]) <= 0
                        ? (first, second)
                        : (second, first);
                    return new NicknameConflict(groupNames[a], groupNames[b], member.FullName);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Finds a member to be added to the group who would see two different nicknames for someone: the one this group uses
    /// and the one of another group the member belongs to. Members already in the group are not checked. Returns null if there is none.
    /// </summary>
    public async Task<MemberNicknameConflict?> FindMemberConflictAsync(int groupId, IReadOnlyCollection<int> memberIds)
    {
        if (groupId == 0)
        {
            return null;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var own = await db.Nicknames.Where(n => n.GroupId == groupId).ToDictionaryAsync(n => n.PersonId, n => n.Name);
        if (own.Count == 0)
        {
            return null;
        }

        var current = await db.GroupMembers.Where(m => m.GroupId == groupId).Select(m => m.PersonId).ToListAsync();
        var added = memberIds.Except(current).ToList();
        var named = own.Keys.ToList();
        var others = (await db.Nicknames.AsNoTracking().Include(n => n.Group)
                .Where(n => n.GroupId != groupId && named.Contains(n.PersonId)).ToListAsync())
            .Where(n => !StringComparer.CurrentCultureIgnoreCase.Equals(n.Name.Trim(), own[n.PersonId].Trim()))
            .ToList();
        var otherGroups = others.Select(n => n.GroupId).Distinct().ToList();
        var memberships = await db.GroupMembers.Where(m => added.Contains(m.PersonId) && otherGroups.Contains(m.GroupId)).ToListAsync();
        var conflict = memberships
            .SelectMany(m => others.Where(n => n.GroupId == m.GroupId).Select(n => (m.PersonId, Nickname: n)))
            .OrderBy(c => c.PersonId)
            .ThenBy(c => c.Nickname.Group!.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(c => c.Nickname.PersonId)
            .Select(c => ((int, Nickname)?)c)
            .FirstOrDefault();
        if (conflict is not { } found)
        {
            return null;
        }

        var (memberId, nickname) = found;
        var people = await db.People.AsNoTracking().Include(p => p.LastName)
            .Where(p => p.Id == memberId || p.Id == nickname.PersonId).ToDictionaryAsync(p => p.Id, p => p.FullName);
        return new MemberNicknameConflict(people[memberId], people[nickname.PersonId], own[nickname.PersonId], nickname.Group!.Name, nickname.Name);
    }
}
