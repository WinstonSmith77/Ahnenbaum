using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>Checks the data of a file before it is imported.</summary>
public static class JsonDumpCheck
{
    /// <summary>Whether every id is unique and positive, every reference points into the dump, and the rules of the app hold.</summary>
    public static bool IsValid(JsonDump dump)
    {
        if (dump.LastNames is null || dump.People is null || dump.Marriages is null || dump.Photos is null || dump.MarriagePhotos is null
            || dump.Groups is null || dump.GroupMembers is null || dump.Nicknames is null)
        {
            return false;
        }

        if (dump.LastNames.Any(n => n is null || n.Id <= 0 || string.IsNullOrWhiteSpace(n.Name) || n.Name.Trim().Length > 200)
            || dump.LastNames.Select(n => n.Id).Distinct().Count() != dump.LastNames.Count
            || dump.LastNames.Select(n => n.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != dump.LastNames.Count)
        {
            return false;
        }

        var names = dump.LastNames.Select(n => n.Id).ToHashSet();
        if (dump.People.Any(p => p is null) || dump.Marriages.Any(m => m is null) || dump.Photos.Any(p => p is null)
            || dump.MarriagePhotos.Any(p => p is null))
        {
            return false;
        }

        var people = new Dictionary<int, DumpPerson>();
        foreach (var p in dump.People)
        {
            if (p.Id <= 0 || !people.TryAdd(p.Id, p))
            {
                return false;
            }
        }

        foreach (var p in dump.People)
        {
            if (p.FirstNames is null || p.FirstNames.Count == 0 || p.FirstNames.Any(string.IsNullOrWhiteSpace)
                || string.Join(' ', p.FirstNames).Length > 200
                || p.MainFirstName is not null && !p.FirstNames.Contains(p.MainFirstName)
                || !Enum.IsDefined(p.Sex)
                || p.FirstNameCertainties.Count > 0 && p.FirstNameCertainties.Count != p.FirstNames.Count
                || p.FirstNameCertainties.Concat(p.Certainty.All().Select(f => f.Level)).Any(level => !Enum.IsDefined(level))
                || p.LastNameId is int l && !names.Contains(l)
                || p.BirthNameId is int b && !names.Contains(b)
                || p.FatherId is int f && !people.ContainsKey(f)
                || p.MotherId is int m && !people.ContainsKey(m)
                || p.FatherId is not null && p.FatherId == p.MotherId
                || TooLong(p.BirthDate, 100) || TooLong(p.DeathDate, 100)
                || TooLong(p.BirthPlace, 200) || TooLong(p.DeathPlace, 200))
            {
                return false;
            }
        }
        if (HasCycle(people))
        {
            return false;
        }

        if (dump.Marriages.Any(m => m.Id <= 0 || m.Person1Id == m.Person2Id
                || !people.ContainsKey(m.Person1Id) || !people.ContainsKey(m.Person2Id)
                || TooLong(m.Date, 100) || TooLong(m.DivorceDate, 100) || TooLong(m.Place, 200))
            || dump.Marriages.Select(m => m.Id).Distinct().Count() != dump.Marriages.Count
            || dump.Marriages.Select(m => (Math.Min(m.Person1Id, m.Person2Id), Math.Max(m.Person1Id, m.Person2Id))).Distinct().Count() != dump.Marriages.Count)
        {
            return false;
        }

        var marriages = dump.Marriages.Select(m => m.Id).ToHashSet();
        return dump.Photos.All(p => people.ContainsKey(p.PersonId) && IsPhoto(p.Data))
            && dump.MarriagePhotos.All(p => marriages.Contains(p.MarriageId) && IsPhoto(p.Data))
            // Person or marriage and time name the file of a photo.
            && dump.MarriagePhotos.Select(p => (p.MarriageId, JsonDumpService.Utc(p.UpdatedAt))).Distinct().Count() == dump.MarriagePhotos.Count
            && dump.Photos.Select(p => (p.PersonId, JsonDumpService.Utc(p.UpdatedAt))).Distinct().Count() == dump.Photos.Count
            && GroupsAreValid(dump, people);
    }

    private static bool IsPhoto(byte[]? data) => data is not null && data.Length <= PersonService.MaxPhotoBytes && PersonService.IsJpeg(data);

    private static bool GroupsAreValid(JsonDump dump, Dictionary<int, DumpPerson> people)
    {
        if (dump.Groups.Any(g => g is null || g.Id <= 0 || string.IsNullOrWhiteSpace(g.Name) || g.Name.Trim().Length > PersonGroup.MaxNameLength)
            || dump.Groups.Select(g => g.Id).Distinct().Count() != dump.Groups.Count
            || dump.Groups.Select(g => g.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != dump.Groups.Count)
        {
            return false;
        }

        var groups = dump.Groups.Select(g => g.Id).ToHashSet();
        return dump.GroupMembers.All(m => m is not null && groups.Contains(m.GroupId) && people.ContainsKey(m.PersonId))
            && dump.GroupMembers.Select(m => (m.GroupId, m.PersonId)).Distinct().Count() == dump.GroupMembers.Count
            && dump.Nicknames.All(n => n is not null && groups.Contains(n.GroupId) && people.ContainsKey(n.PersonId)
                && !string.IsNullOrWhiteSpace(n.Name) && n.Name.Trim().Length <= Nickname.MaxLength)
            && dump.Nicknames.Select(n => (n.GroupId, n.PersonId)).Distinct().Count() == dump.Nicknames.Count;
    }

    private static bool TooLong(string? text, int max) => text is not null && text.Length > max;

    /// <summary>Whether someone is their own ancestor.</summary>
    private static bool HasCycle(Dictionary<int, DumpPerson> people)
    {
        var done = new HashSet<int>();
        var onPath = new HashSet<int>();

        bool Visit(int id)
        {
            if (done.Contains(id))
            {
                return false;
            }

            if (!onPath.Add(id))
            {
                return true;
            }

            var p = people[id];
            if (p.FatherId is int f && Visit(f) || p.MotherId is int m && Visit(m))
            {
                return true;
            }

            onPath.Remove(id);
            done.Add(id);
            return false;
        }

        return people.Keys.Any(Visit);
    }
}
