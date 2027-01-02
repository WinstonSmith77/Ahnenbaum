using System.Text.Json;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>From the file to the flat lists.</summary>
public static partial class JsonTree
{
    /// <summary>Reads a file into the flat form. Returns it, or an error message (a UI text key).</summary>
    public static async Task<(JsonDump? Dump, string? Error)> ReadAsync(Stream stream)
    {
        TreeFile? file;
        try
        {
            file = await JsonSerializer.DeserializeAsync<TreeFile>(stream, Options);
        }
        catch (JsonException)
        {
            return (null, "This file is not an Ahnenbaum JSON dump.");
        }

        if (file is null || file.Format != FormatName)
        {
            return (null, "This file is not an Ahnenbaum JSON dump.");
        }

        if (file.Version > CurrentVersion)
        {
            return (null, "This file was made by a newer version of Ahnenbaum.");
        }

        if (file.Version < OldestVersion)
        {
            return (null, "This file has an older format that can no longer be imported.");
        }

        var dump = FromFile(file);
        return dump is null ? (null, "The file contains invalid data and was not imported.") : (dump, null);
    }

    /// <summary>A parent or spouse: a person read in full (by new id), or a key to look up once the whole file is read.</summary>
    private readonly record struct Link(int? Id, int? Key);

    /// <summary>
    /// Turns the nested people into flat lists, numbering them 1, 2, 3 … in the order of the file.
    /// Returns null if the nesting itself is broken: a node that is neither a person nor a pointer,
    /// a key used twice, or a pointer to a key that is not in the file.
    /// Everything else (an empty first name, for example) is checked on the flat lists.
    /// </summary>
    private static JsonDump? FromFile(TreeFile file)
    {
        if (file.People is null)
        {
            return null;
        }

        var nameIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var lastNames = new List<DumpLastName>();
        var people = new List<(DumpPerson Person, Link? Father, Link? Mother)>();
        var marriages = new List<(int Person1Id, int SpouseKey, MarriageNode Marriage)>();
        var photos = new List<DumpPhoto>();
        var groupIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var groups = new List<DumpGroup>();
        var members = new List<DumpGroupMember>();
        var nicknames = new List<DumpNickname>();
        var idByKey = new Dictionary<int, int>();

        int? NameId(string? name)
        {
            if (name is null)
            {
                return null;
            }

            var trimmed = name.Trim();
            if (!nameIds.TryGetValue(trimmed, out var id))
            {
                nameIds[trimmed] = id = lastNames.Count + 1;
                lastNames.Add(new DumpLastName(id, trimmed));
            }
            return id;
        }

        int? GroupId(string? name)
        {
            if (name is null)
            {
                return null;
            }

            var trimmed = name.Trim();
            if (!groupIds.TryGetValue(trimmed, out var id))
            {
                groupIds[trimmed] = id = groups.Count + 1;
                groups.Add(new DumpGroup(id, trimmed));
            }
            return id;
        }

        if (file.Groups?.Any(g => GroupId(g) is null) == true)
        {
            return null;
        }

        // Returns the link to the person, or null if the node is broken.
        Link? Visit(Node node)
        {
            if (node.Ref is int reference)
            {
                return node.Key is null && node.FirstNames is null && node.FirstName is null && node.Father is null && node.Mother is null
                    ? new Link(null, reference) : null;
            }

            var id = people.Count + 1;
            if (node.Key is int key && !idByKey.TryAdd(key, id))
            {
                return null;
            }
            // Reserve the place (and the id) before the parents, so that names keep the order of the file.
            people.Add(default);
            var lastName = NameId(node.LastName);
            var birthName = NameId(node.BirthName);

            Link? father = null, mother = null;
            if (node.Father is not null && (father = Visit(node.Father)) is null
                || node.Mother is not null && (mother = Visit(node.Mother)) is null)
            {
                return null;
            }

            people[id - 1] = (new DumpPerson(
                id, node.FirstNames ?? Person.SplitFirstNames(node.FirstName), node.MainFirstName, lastName, birthName, node.Sex ?? Sex.Unknown,
                node.BirthDate, node.BirthPlace, node.DeathDate, node.DeathPlace, node.Notes,
                null, null, node.FirstNameCertainties ?? [], node.Certainty ?? new()), father, mother);
            foreach (var m in node.Marriages ?? [])
            {
                if (m is null || m.Photos?.Contains(null!) == true)
                {
                    return null;
                }

                marriages.Add((id, m.Spouse, m));
            }
            foreach (var photo in node.Photos ?? (node.Photo is null ? [] : [node.Photo]))
            {
                if (photo is null)
                {
                    return null;
                }

                photos.Add(new DumpPhoto(id, photo.UpdatedAt, photo.Data, photo.Date));
            }

            foreach (var group in node.Groups ?? [])
            {
                if (GroupId(group) is not int groupId)
                {
                    return null;
                }

                members.Add(new DumpGroupMember(groupId, id));
            }

            foreach (var (group, nickname) in node.Nicknames ?? [])
            {
                if (nickname is null)
                {
                    return null;
                }

                nicknames.Add(new DumpNickname(GroupId(group)!.Value, id, nickname));
            }

            return new Link(id, null);
        }

        // At the top only people in full: a pointer there would add nothing.
        if (file.People.Any(n => n is null || n.Ref is not null || Visit(n) is null))
        {
            return null;
        }

        int? Resolve(Link? link) => link switch
        {
            null => null,
            { Id: int id } => id,
            { Key: int key } => idByKey.TryGetValue(key, out var id) ? id : 0,
            _ => 0,
        };

        var flatPeople = new List<DumpPerson>();
        foreach (var (person, father, mother) in people)
        {
            var (f, m) = (Resolve(father), Resolve(mother));
            if (f == 0 || m == 0)
            {
                return null;
            }

            flatPeople.Add(person with { FatherId = f, MotherId = m });
        }

        var flatMarriages = new List<DumpMarriage>();
        var marriagePhotos = new List<DumpMarriagePhoto>();
        foreach (var (person1Id, spouseKey, m) in marriages)
        {
            if (!idByKey.TryGetValue(spouseKey, out var spouseId))
            {
                return null;
            }

            flatMarriages.Add(new DumpMarriage(flatMarriages.Count + 1, person1Id, spouseId, m.Date, m.Place, m.Divorced, m.DivorceDate));
            marriagePhotos.AddRange((m.Photos ?? []).Select(p => new DumpMarriagePhoto(flatMarriages.Count, p.UpdatedAt, p.Data, p.Date)));
        }

        return new JsonDump
        {
            ExportedAt = file.ExportedAt,
            LastNames = lastNames,
            People = flatPeople,
            Marriages = flatMarriages,
            Photos = photos,
            MarriagePhotos = marriagePhotos,
            Groups = groups,
            GroupMembers = members,
            Nicknames = nicknames,
        };
    }
}
