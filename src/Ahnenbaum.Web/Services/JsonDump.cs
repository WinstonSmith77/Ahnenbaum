using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// All data, flat and linked by ids, as the import checks and writes it.
/// The file itself is nested by ancestors, see <see cref="JsonTree"/>.
/// </summary>
public record JsonDump
{
    public DateTime ExportedAt { get; init; }
    public List<DumpLastName> LastNames { get; init; } = [];
    public List<DumpPerson> People { get; init; } = [];
    public List<DumpMarriage> Marriages { get; init; } = [];
    public List<DumpPhoto> Photos { get; init; } = [];
    public List<DumpMarriagePhoto> MarriagePhotos { get; init; } = [];
    public List<DumpGroup> Groups { get; init; } = [];
    public List<DumpGroupMember> GroupMembers { get; init; } = [];
    public List<DumpNickname> Nicknames { get; init; } = [];
}

public record DumpLastName(int Id, string Name);

public record DumpPerson(
    int Id, List<string> FirstNames, string? MainFirstName, int? LastNameId, int? BirthNameId, Sex Sex,
    string? BirthDate, string? BirthPlace, string? DeathDate, string? DeathPlace, string? Notes,
    int? FatherId, int? MotherId, List<Certainty> FirstNameCertainties, FieldCertainties Certainty);

public record DumpMarriage(
    int Id, int Person1Id, int Person2Id, string? Date, string? Place, bool Divorced, string? DivorceDate);

/// <summary>A photo; the photos of a person are listed in their order, the main one first.</summary>
public record DumpPhoto(int PersonId, DateTime UpdatedAt, byte[] Data);

/// <summary>A photo of a couple; also listed in their order.</summary>
public record DumpMarriagePhoto(int MarriageId, DateTime UpdatedAt, byte[] Data);

public record DumpGroup(int Id, string Name);

public record DumpGroupMember(int GroupId, int PersonId);

public record DumpNickname(int GroupId, int PersonId, string Name);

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
                photos.Add(new DumpPhoto(p.PersonId, DateTime.SpecifyKind(p.UpdatedAt, DateTimeKind.Utc), data));
            }
        }

        var marriagePhotos = new List<DumpMarriagePhoto>();
        foreach (var p in await db.MarriagePhotos.OrderBy(p => p.MarriageId).ThenBy(p => p.Position).ThenBy(p => p.Id).ToListAsync())
        {
            if (folder is not null && await PhotoFiles.ReadAsync(folder, p.FileName) is { } data)
            {
                marriagePhotos.Add(new DumpMarriagePhoto(p.MarriageId, DateTime.SpecifyKind(p.UpdatedAt, DateTimeKind.Utc), data));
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

        return dump is not null && IsValid(dump) ? (dump, null) : (null, "The file contains invalid data and was not imported.");
    }

    /// <summary>
    /// Replaces all data in the database with the dump, in one transaction,
    /// after copying the database to e.g. "ahnenbaum.before-Import-2026-12-21-153000.abdb".
    /// Returns the file name of that copy, or null if there is none.
    /// </summary>
    public async Task<string?> ImportAsync(JsonDump dump)
    {
        if (!IsValid(dump))
        {
            throw new ArgumentException("The dump is not valid.", nameof(dump));
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var backup = DatabaseMigrator.BackUp(db, $"Import-{DateTime.Now:yyyy-MM-dd-HHmmss}");

        // The photo files first: should the import fail later, they are only unused files, deleted at the next start.
        // The photos of each person and couple keep their order.
        var photos = dump.Photos.Select((p, i) => new PersonPhoto
        {
            PersonId = p.PersonId,
            UpdatedAt = Utc(p.UpdatedAt),
            Position = dump.Photos.Take(i).Count(q => q.PersonId == p.PersonId),
        }).ToList();
        var marriagePhotos = dump.MarriagePhotos.Select((p, i) => new MarriagePhoto
        {
            MarriageId = p.MarriageId,
            UpdatedAt = Utc(p.UpdatedAt),
            Position = dump.MarriagePhotos.Take(i).Count(q => q.MarriageId == p.MarriageId),
        }).ToList();
        var files = photos.Zip(dump.Photos, (photo, source) => (photo.FileName, source.Data))
            .Concat(marriagePhotos.Zip(dump.MarriagePhotos, (photo, source) => (photo.FileName, source.Data))).ToList();
        if (files.Count > 0)
        {
            var folder = PhotoFiles.FolderOf(db) ?? throw new InvalidOperationException("Photos need a database stored in a file.");
            foreach (var (name, data) in files)
            {
                await PhotoFiles.WriteAsync(folder, name, data);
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
            Id = p.Id, FirstNames = Person.CleanFirstNames(p.FirstNames),
            MainFirstName = Person.CleanMainFirstName(Person.CleanFirstNames(p.FirstNames), p.MainFirstName),
            FirstNameCertainties = Person.CleanFirstNameCertainties(p.FirstNames, p.FirstNameCertainties),
            Certainty = p.Certainty with { },
            LastNameId = p.LastNameId, BirthNameId = p.BirthNameId, Sex = p.Sex,
            BirthDate = StoredDate(p.BirthDate), BirthPlace = p.BirthPlace, DeathDate = StoredDate(p.DeathDate), DeathPlace = p.DeathPlace, Notes = p.Notes,
        }).ToList();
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
        }));
        db.Photos.AddRange(photos);
        db.MarriagePhotos.AddRange(marriagePhotos);
        db.Groups.AddRange(dump.Groups.Select(g => new PersonGroup { Id = g.Id, Name = g.Name.Trim() }));
        db.GroupMembers.AddRange(dump.GroupMembers.Select(m => new GroupMember { GroupId = m.GroupId, PersonId = m.PersonId }));
        db.Nicknames.AddRange(dump.Nicknames.Select(n => new Nickname { GroupId = n.GroupId, PersonId = n.PersonId, Name = n.Name.Trim() }));
        await db.SaveChangesAsync();

        await transaction.CommitAsync();
        return backup is null ? null : Path.GetFileName(backup);
    }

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
            && dump.MarriagePhotos.Select(p => (p.MarriageId, Utc(p.UpdatedAt))).Distinct().Count() == dump.MarriagePhotos.Count
            && dump.Photos.Select(p => (p.PersonId, Utc(p.UpdatedAt))).Distinct().Count() == dump.Photos.Count
            && GroupsAreValid(dump, people);
    }

    private static bool IsPhoto(byte[]? data) => data is not null && data.Length <= PersonService.MaxPhotoBytes && PersonService.IsJpeg(data);

    /// <summary>The date as the forms store it, e.g. "ABT 1850" for "about 1850"; an unclear one is kept and listed on the start page.</summary>
    private static string? StoredDate(string? text) => GenealogyDate.TryNormalize(text, out var value) ? value : text;

    /// <summary>The time as stored: files carry UTC times, older ones possibly without a kind.</summary>
    private static DateTime Utc(DateTime time) => time.Kind == DateTimeKind.Unspecified ? time : time.ToUniversalTime();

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
