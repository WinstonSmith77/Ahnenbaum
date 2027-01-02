using System.Text.Json;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>From the flat lists to the file.</summary>
public static partial class JsonTree
{
    public static byte[] Write(JsonDump dump) => JsonSerializer.SerializeToUtf8Bytes(ToFile(dump), Options);

    private static TreeFile ToFile(JsonDump dump)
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
                        marriagePhotos[m.Id].Any() ? marriagePhotos[m.Id].Select(p => new Photo(p.UpdatedAt, p.Data, p.Date)).ToList() : null)).ToList()
                    : null,
                Photos = photos[id].Any() ? photos[id].Select(p => new Photo(p.UpdatedAt, p.Data, p.Date)).ToList() : null,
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
}
