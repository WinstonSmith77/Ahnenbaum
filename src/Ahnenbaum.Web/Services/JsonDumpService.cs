using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>Exports all data as a JSON file (see <see cref="JsonTree"/>) and imports it again.</summary>
public class JsonDumpService(IDbContextFactory<FamilyTreeDbContext> dbFactory)
{
    /// <summary>The largest file accepted for import: about as much as an export can have, as both are kept in memory.</summary>
    public const long MaxFileBytes = 2_000_000_000;

    public async Task<JsonDump> CreateAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var folder = PhotoFiles.FolderOf(db);
        var photos = new List<DumpPhoto>();
        foreach (var p in await db.Photos.OrderBy(p => p.PersonId).ThenBy(p => p.Position).ThenBy(p => p.Id).ToListAsync())
        {
            // SQLite returns the times without a kind; they are stored as UTC. A missing file leaves the person without a photo.
            if (folder is not null && await PhotoFiles.ReadAsync(folder, p.FileName) is { } data)
            {
                photos.Add(new DumpPhoto(p.PersonId, DateTime.SpecifyKind(p.UpdatedAt, DateTimeKind.Utc), data, p.DateTaken));
            }
        }

        var marriagePhotos = new List<DumpMarriagePhoto>();
        foreach (var p in await db.MarriagePhotos.OrderBy(p => p.MarriageId).ThenBy(p => p.Position).ThenBy(p => p.Id).ToListAsync())
        {
            if (folder is not null && await PhotoFiles.ReadAsync(folder, p.FileName) is { } data)
            {
                marriagePhotos.Add(new DumpMarriagePhoto(p.MarriageId, DateTime.SpecifyKind(p.UpdatedAt, DateTimeKind.Utc), data, p.DateTaken));
            }
        }

        return new JsonDump
        {
            ExportedAt = DateTime.UtcNow,
            LastNames = await db.LastNames.OrderBy(n => n.Id).Select(n => new DumpLastName(n.Id, n.Name)).ToListAsync(),
            People = await db.People.OrderBy(p => p.Id).Select(p => new DumpPerson(
                p.Id, p.FirstNames, p.MainFirstName, p.LastNameId, p.BirthNameId, p.Sex,
                p.BirthDate, p.BirthPlace, p.DeathDate, p.DeathPlace, p.Notes,
                p.FatherId, p.MotherId, p.FirstNameCertainties, p.Certainty)).ToListAsync(),
            Marriages = await db.Marriages.OrderBy(m => m.Id).Select(m => new DumpMarriage(
                m.Id, m.Person1Id, m.Person2Id, m.Date, m.Place, m.Divorced, m.DivorceDate)).ToListAsync(),
            Photos = photos,
            MarriagePhotos = marriagePhotos,
            Groups = await db.Groups.OrderBy(g => g.Id).Select(g => new DumpGroup(g.Id, g.Name)).ToListAsync(),
            GroupMembers = await db.GroupMembers.OrderBy(m => m.Id).Select(m => new DumpGroupMember(m.GroupId, m.PersonId)).ToListAsync(),
            Nicknames = await db.Nicknames.OrderBy(n => n.Id).Select(n => new DumpNickname(n.GroupId, n.PersonId, n.Name)).ToListAsync(),
        };
    }

    /// <summary>The JSON file: everyone nested by ancestors, see <see cref="JsonTree"/>.</summary>
    public async Task<byte[]> ExportAsync() => JsonTree.Write(await CreateAsync());

    /// <summary>Reads and checks a file. Returns its data, or an error message (a UI text key).</summary>
    public static async Task<(JsonDump? Dump, string? Error)> ReadAsync(Stream stream)
    {
        var (dump, error) = await JsonTree.ReadAsync(stream);
        if (error is not null)
        {
            return (null, error);
        }

        return dump is not null && JsonDumpCheck.IsValid(dump) ? (dump, null) : (null, "The file contains invalid data and was not imported.");
    }

    /// <summary>
    /// Replaces all data in the database with the dump, in one transaction,
    /// after copying the database to e.g. "ahnenbaum.before-Import-2026-12-21-153000.abdb".
    /// Returns the file name of that copy, or null if there is none.
    /// </summary>
    public async Task<string?> ImportAsync(JsonDump dump)
    {
        if (!JsonDumpCheck.IsValid(dump))
        {
            throw new ArgumentException("The dump is not valid.", nameof(dump));
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var backup = DatabaseMigrator.BackUp(db, $"Import-{DateTime.Now:yyyy-MM-dd-HHmmss}");

        // The photo files first: should the import fail later, they are only unused files, deleted at the next start.
        // The photos of each person and couple keep their order.
        var positions = Positions(dump.Photos.Select(p => p.PersonId));
        var photos = dump.Photos.Select((p, i) => new PersonPhoto
        {
            PersonId = p.PersonId,
            UpdatedAt = Utc(p.UpdatedAt),
            Position = positions[i],
            DateTaken = StoredDate(p.Date),
        }).ToList();
        var marriagePositions = Positions(dump.MarriagePhotos.Select(p => p.MarriageId));
        var marriagePhotos = dump.MarriagePhotos.Select((p, i) => new MarriagePhoto
        {
            MarriageId = p.MarriageId,
            UpdatedAt = Utc(p.UpdatedAt),
            Position = marriagePositions[i],
            DateTaken = StoredDate(p.Date),
        }).ToList();
        var files = photos.Zip(dump.Photos, (photo, source) => (Photo: (IPhoto)photo, source.Data))
            .Concat(marriagePhotos.Zip(dump.MarriagePhotos, (photo, source) => (Photo: (IPhoto)photo, source.Data))).ToList();
        if (files.Count > 0)
        {
            var folder = PhotoFiles.FolderOf(db) ?? throw new InvalidOperationException("Photos need a database stored in a file.");
            var lastNames = dump.LastNames.ToDictionary(n => n.Id, n => n.Name.Trim());
            var nameOf = dump.People.ToDictionary(p => p.Id, p => PhotoNames.Of(new Person
            {
                FirstNames = p.FirstNames,
                MainFirstName = p.MainFirstName,
                LastName = p.LastNameId is int id ? new LastName { Name = lastNames[id] } : null,
            }));
            var couples = dump.Marriages.ToDictionary(m => m.Id, m => $"{nameOf[m.Person1Id]}_{nameOf[m.Person2Id]}");
            var claimed = new HashSet<string>(PhotoNames.Comparer);
            var times = new HashSet<(bool, int, DateTime)>();
            foreach (var (photo, data) in files)
            {
                var (ofCouple, owner) = photo is MarriagePhoto m ? (true, m.MarriageId) : (false, ((PersonPhoto)photo).PersonId);
                // Owner and time are unique, also if the file was written by hand without the times.
                while (!times.Add((ofCouple, owner, photo.UpdatedAt)))
                {
                    photo.UpdatedAt = photo.UpdatedAt.AddTicks(1);
                }

                // A file from before is kept, as the copy just made needs it; one with the same picture is used again.
                photo.SavedName = PhotoNames.Free(folder, (ofCouple ? couples : nameOf)[owner],
                    file => new FileInfo(file).Length == data.Length && File.ReadAllBytes(file).AsSpan().SequenceEqual(data), claimed);
                claimed.Add(photo.FileName);
                await PhotoFiles.WriteAsync(folder, photo.FileName, data);
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        await db.Nicknames.ExecuteDeleteAsync();
        await db.GroupMembers.ExecuteDeleteAsync();
        await db.Groups.ExecuteDeleteAsync();
        await db.Photos.ExecuteDeleteAsync();
        await db.MarriagePhotos.ExecuteDeleteAsync();
        await db.Marriages.ExecuteDeleteAsync();
        await db.People.ExecuteUpdateAsync(s => s.SetProperty(p => p.FatherId, (int?)null).SetProperty(p => p.MotherId, (int?)null));
        await db.People.ExecuteDeleteAsync();
        await db.LastNames.ExecuteDeleteAsync();

        db.LastNames.AddRange(dump.LastNames.Select(n => new LastName { Id = n.Id, Name = n.Name.Trim() }));
        await db.SaveChangesAsync();

        // Parents are set in a second step, so that the order of the people does not matter.
        var people = dump.People.Select(p => new Person
        {
            Id = p.Id, FirstNames = p.FirstNames, MainFirstName = p.MainFirstName, FirstNameCertainties = p.FirstNameCertainties, Certainty = p.Certainty,
            LastNameId = p.LastNameId, BirthNameId = p.BirthNameId, Sex = p.Sex,
            BirthDate = StoredDate(p.BirthDate), BirthPlace = p.BirthPlace, DeathDate = StoredDate(p.DeathDate), DeathPlace = p.DeathPlace, Notes = p.Notes,
        }.CleanCopy()).ToList();
        db.People.AddRange(people);
        await db.SaveChangesAsync();
        foreach (var (person, source) in people.Zip(dump.People))
        {
            person.FatherId = source.FatherId;
            person.MotherId = source.MotherId;
        }

        db.Marriages.AddRange(dump.Marriages.Select(m => new Marriage
        {
            Id = m.Id, Person1Id = m.Person1Id, Person2Id = m.Person2Id,
            Date = StoredDate(m.Date), Place = m.Place, Divorced = m.Divorced, DivorceDate = StoredDate(m.DivorceDate),
        }.CleanCopy()));
        db.Photos.AddRange(photos);
        db.MarriagePhotos.AddRange(marriagePhotos);
        db.Groups.AddRange(dump.Groups.Select(g => new PersonGroup { Id = g.Id, Name = g.Name.Trim() }));
        db.GroupMembers.AddRange(dump.GroupMembers.Select(m => new GroupMember { GroupId = m.GroupId, PersonId = m.PersonId }));
        db.Nicknames.AddRange(dump.Nicknames.Select(n => new Nickname { GroupId = n.GroupId, PersonId = n.PersonId, Name = n.Name.Trim() }));
        await db.SaveChangesAsync();

        await transaction.CommitAsync();
        return backup is null ? null : Path.GetFileName(backup);
    }

    /// <summary>The date as the forms store it, e.g. "ABT 1850" for "about 1850"; an unclear one is kept; the start page lists those of people and marriages.</summary>
    private static string? StoredDate(string? text) => GenealogyDate.TryNormalize(text, out var value) ? value : text;

    /// <summary>For each photo, given by whose it is, how many of the same person or couple come before it.</summary>
    private static List<int> Positions(IEnumerable<int> owners)
    {
        var counts = new Dictionary<int, int>();
        var positions = new List<int>();
        foreach (var owner in owners)
        {
            var position = counts.GetValueOrDefault(owner);
            positions.Add(position);
            counts[owner] = position + 1;
        }

        return positions;
    }

    /// <summary>The time as stored: files carry UTC times, older ones possibly without a kind.</summary>
    private static DateTime Utc(DateTime time) => time.Kind == DateTimeKind.Unspecified ? time : time.ToUniversalTime();
}
