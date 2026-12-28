using System.Text.Json;
using System.Text.Json.Serialization;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// The JSON file, nested by ancestors: "people" lists everyone who has no children,
/// and each person holds their "father" and "mother", who hold theirs, and so on.
/// Everyone is written in full once. Where someone comes up again (the parents of siblings, a spouse),
/// the file points to them by a "key" that exists only in the file: <c>{"ref": 1}</c>, or <c>"spouse": 1</c>
/// in a marriage. Only people pointed to get a key; database ids are not written, so an import numbers everyone anew.
/// Last names are text, marriages and the photos (base64, the main one first) sit inside the person, a marriage with its own photos inside the first spouse.
/// "groups" lists the names of all groups; a person names the groups they belong to and their nicknames by group.
/// </summary>
public static class JsonTree
{
    public const string FormatName = "ahnenbaum";
    public const int CurrentVersion = 8;

    /// <summary>
    /// Files since version 2 can be imported: that one had all first names in one text ("firstName"),
    /// version 3 no "mainFirstName", version 4 no groups, version 5 at most one "photo" instead of "photos",
    /// version 6 no levels of certainty, version 7 no photos of marriages.
    /// </summary>
    private const int OldestVersion = 2;

    public record TreeFile
    {
        public string? Format { get; init; }
        public int Version { get; init; }
        public DateTime ExportedAt { get; init; }
        public List<string>? Groups { get; init; }
        public List<Node>? People { get; init; }
    }

    /// <summary>A person, or with <see cref="Ref"/> only a pointer to the person with that <see cref="Key"/>.</summary>
    public record Node
    {
        public int? Ref { get; init; }
        public int? Key { get; init; }
        public List<string>? FirstNames { get; init; }

        /// <summary>The name the person goes by, if it is not the first one.</summary>
        public string? MainFirstName { get; init; }

        /// <summary>How sure each of the first names is; missing if all are.</summary>
        public List<Certainty>? FirstNameCertainties { get; init; }

        /// <summary>The other fields that are not sure; missing if all are.</summary>
        public FieldCertainties? Certainty { get; init; }

        /// <summary>Only in files of version 2.</summary>
        public string? FirstName { get; init; }
        public string? LastName { get; init; }
        public string? BirthName { get; init; }
        public Sex? Sex { get; init; }
        public string? BirthDate { get; init; }
        public string? BirthPlace { get; init; }
        public string? DeathDate { get; init; }
        public string? DeathPlace { get; init; }
        public string? Notes { get; init; }
        public List<MarriageNode>? Marriages { get; init; }
        public List<Photo>? Photos { get; init; }

        /// <summary>Only in files up to version 5, which had at most one photo per person.</summary>
        public Photo? Photo { get; init; }

        /// <summary>The names of the groups the person belongs to.</summary>
        public List<string>? Groups { get; init; }

        /// <summary>What the members of a group call the person, by the name of the group.</summary>
        public Dictionary<string, string>? Nicknames { get; init; }
        public Node? Father { get; init; }
        public Node? Mother { get; init; }
    }

    /// <summary>A marriage; <see cref="Spouse"/> is the key of the other spouse.</summary>
    public record MarriageNode(int Spouse, string? Date, string? Place, bool Divorced, string? DivorceDate, List<Photo>? Photos = null);

    public record Photo(DateTime UpdatedAt, byte[] Data);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        // Every generation is two levels deeper.
        MaxDepth = 1024,
    };

    public static byte[] Write(JsonDump dump) => JsonSerializer.SerializeToUtf8Bytes(ToFile(dump), Options);

    public static TreeFile ToFile(JsonDump dump)
    {
        var names = dump.LastNames.ToDictionary(n => n.Id, n => n.Name);
        var people = dump.People.ToDictionary(p => p.Id);
        var marriages = dump.Marriages.ToLookup(m => m.Person1Id);
        var photos = dump.Photos.ToLookup(p => p.PersonId);
        var marriagePhotos = dump.MarriagePhotos.ToLookup(p => p.MarriageId);
        var groupNames = dump.Groups.ToDictionary(g => g.Id, g => g.Name);
        var memberships = dump.GroupMembers.ToLookup(m => m.PersonId, m => groupNames[m.GroupId]);
        var nicknames = dump.Nicknames.ToLookup(n => n.PersonId);
        var childCount = dump.People.SelectMany(p => new[] { p.FatherId, p.MotherId }).OfType<int>()
            .GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        // Without cycles, everyone is the ancestor of someone without children, or has none themselves.
        var top = dump.People.Where(p => !childCount.ContainsKey(p.Id)).Select(p => p.Id).ToList();

        // A key for everyone written again after their first time (once per child), and for every second spouse,
        // numbered in the order in which the people are written in full.
        var needsKey = childCount.Where(c => c.Value > 1).Select(c => c.Key)
            .Concat(dump.Marriages.Select(m => m.Person2Id)).ToHashSet();
        var keys = new Dictionary<int, int>();
        var order = new HashSet<int>();
        void Number(int id)
        {
            if (!order.Add(id))
            {
                return;
            }

            if (needsKey.Contains(id))
            {
                keys[id] = keys.Count + 1;
            }

            var p = people[id];
            if (p.FatherId is int f)
            {
                Number(f);
            }

            if (p.MotherId is int m)
            {
                Number(m);
            }
        }
        top.ForEach(Number);

        var written = new HashSet<int>();
        Node Build(int id)
        {
            if (!written.Add(id))
            {
                return new Node { Ref = keys[id] };
            }

            var p = people[id];
            return new Node
            {
                Key = keys.TryGetValue(id, out var key) ? key : null,
                FirstNames = p.FirstNames,
                MainFirstName = p.MainFirstName,
                FirstNameCertainties = p.FirstNameCertainties.Count > 0 ? p.FirstNameCertainties : null,
                Certainty = p.Certainty == new FieldCertainties() ? null : p.Certainty,
                LastName = p.LastNameId is int l ? names[l] : null,
                BirthName = p.BirthNameId is int b ? names[b] : null,
                Sex = p.Sex,
                BirthDate = p.BirthDate,
                BirthPlace = p.BirthPlace,
                DeathDate = p.DeathDate,
                DeathPlace = p.DeathPlace,
                Notes = p.Notes,
                Marriages = marriages[id].Any()
                    ? marriages[id].Select(m => new MarriageNode(keys[m.Person2Id], m.Date, m.Place, m.Divorced, m.DivorceDate,
                        marriagePhotos[m.Id].Any() ? marriagePhotos[m.Id].Select(p => new Photo(p.UpdatedAt, p.Data)).ToList() : null)).ToList()
                    : null,
                Photos = photos[id].Any() ? photos[id].Select(p => new Photo(p.UpdatedAt, p.Data)).ToList() : null,
                Groups = memberships[id].Any() ? memberships[id].ToList() : null,
                Nicknames = nicknames[id].Any() ? nicknames[id].ToDictionary(n => groupNames[n.GroupId], n => n.Name) : null,
                Father = p.FatherId is int f ? Build(f) : null,
                Mother = p.MotherId is int m ? Build(m) : null,
            };
        }

        return new TreeFile
        {
            Format = FormatName,
            Version = CurrentVersion,
            ExportedAt = dump.ExportedAt,
            Groups = dump.Groups.Count > 0 ? dump.Groups.Select(g => g.Name).ToList() : null,
            People = top.Select(Build).ToList(),
        };
    }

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
    public static JsonDump? FromFile(TreeFile file)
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

                photos.Add(new DumpPhoto(id, photo.UpdatedAt, photo.Data));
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
            marriagePhotos.AddRange((m.Photos ?? []).Select(p => new DumpMarriagePhoto(flatMarriages.Count, p.UpdatedAt, p.Data)));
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
