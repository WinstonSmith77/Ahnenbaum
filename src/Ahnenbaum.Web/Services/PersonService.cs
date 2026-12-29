using System.Text.Json;
using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>A date that could not be read; <see cref="Field"/> is the UI text naming it.</summary>
public record UnclearDate(string Who, string Field, string Value, string EditUrl);

/// <summary>A photo as a JPEG, with when it was added.</summary>
public record PhotoContent(byte[] Data, DateTime UpdatedAt);

/// <summary>A saved photo of a person or, with <see cref="OfMarriage"/>, of a marriage (the owner), without its image: when it was added, and when it was taken or scanned, if it says so.</summary>
public record PhotoInfo(int Id, int OwnerId, DateTime UpdatedAt, DateOnly? Created, bool OfMarriage = false)
{
    /// <summary>Where the browser gets it; the time makes a new address for a different picture under the same id (after an import).</summary>
    public string Url => $"photos/{(OfMarriage ? "marriage/" : "")}{Id}?v={UpdatedAt.Ticks}";
}

/// <summary>The size of a photo file in bytes and what the file says about itself.</summary>
public record PhotoDetails(long Bytes, JpegMetadata Metadata)
{
    public static PhotoDetails Of(byte[] jpeg) => new(jpeg.Length, JpegMetadata.Read(jpeg));
}

/// <summary>One of the photos given to <see cref="PersonService.SetPhotosAsync"/>: a saved one by its id, or a new one by its JPEG.</summary>
public record PhotoSlot(int? Id, byte[]? Data);

/// <summary>A spouse of a person, together with the marriage that links them.</summary>
public record Spouse(Marriage Marriage, Person Person);

public class PersonService(IDbContextFactory<FamilyTreeDbContext> dbFactory, PhotoDateCache? photoDates = null)
{
    // Without a shared cache (e.g. in tests) the dates are read each time.
    private readonly PhotoDateCache photoDates = photoDates ?? new();

    /// <summary>Whether anyone is recorded yet.</summary>
    public async Task<bool> AnyAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.People.AnyAsync();
    }

    /// <summary>How many people are recorded.</summary>
    public async Task<int> CountAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.People.CountAsync();
    }

    public async Task<List<Person>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        // Sorted here: in the database the first names are a JSON array.
        return (await WithNames(db.People).ToListAsync())
            .OrderBy(p => p.LastName?.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<Person?> FindAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await WithNames(db.People).FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<List<Person>> GetChildrenAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return (await WithNames(db.People).Where(p => p.FatherId == id || p.MotherId == id).ToListAsync())
            .OrderBy(p => p.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<Ancestor>> GetAncestorsAsync(int id)
    {
        var people = (await GetAllAsync()).ToDictionary(p => p.Id);
        return Pedigree.Build(people, id);
    }

    /// <summary>People who can be chosen as a parent of <paramref name="personId"/>.</summary>
    public async Task<List<Person>> GetPossibleParentsAsync(int? personId) => PossibleParents(await GetAllAsync(), personId);

    /// <summary>Those of <paramref name="all"/> who can be chosen as a parent of <paramref name="personId"/>.</summary>
    public static List<Person> PossibleParents(List<Person> all, int? personId)
    {
        if (personId is not int id)
        {
            return all;
        }

        var excluded = Pedigree.Descendants(all, id);
        excluded.Add(id);
        return all.Where(p => !excluded.Contains(p.Id)).ToList();
    }

    /// <summary>Creates or updates the person. Returns an error message, or null on success.</summary>
    public async Task<string?> SaveAsync(Person person)
    {
        var error = await CheckParentsAsync(person);
        if (error is not null)
        {
            return error;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var data = Copy(person);
        var stored = person.Id == 0 ? null : await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == person.Id);
        if (person.Id != 0 && stored is null)
        {
            // Deleted in another tab.
            return "This person does not exist.";
        }

        // A name chosen in the form can be gone by now, as unused ones are deleted.
        int[] names = [.. new[] { data.LastNameId, data.BirthNameId }.OfType<int>().Distinct()];
        if (await db.LastNames.CountAsync(n => names.Contains(n.Id)) != names.Length)
        {
            return Outdated;
        }

        if (data.FirstName.Length > 200)
        {
            return "The first names are too long (at most 200 characters).";
        }

        if (!CheckDate(data.BirthDate, stored?.BirthDate, out var birth))
        {
            return "Please check the date of birth. Write it like 12 Mar 1850, Mar 1850, 1850, about 1850, before 1850 or between 1850 and 1860.";
        }

        if (!CheckDate(data.DeathDate, stored?.DeathDate, out var death))
        {
            return "Please check the date of death. Write it like 12 Mar 1850, Mar 1850, 1850, about 1850, before 1850 or between 1850 and 1860.";
        }

        data.BirthDate = birth;
        data.DeathDate = death;

        if (person.Id == 0)
        {
            db.People.Add(data);
        }
        else
        {
            db.People.Update(data);
        }

        await db.SaveChangesAsync();
        person.Id = data.Id;
        return null;
    }

    /// <summary>The error message when what a form shows is no longer what is stored.</summary>
    public const string Outdated = "The data was changed in another window or tab since you opened this form. Please open the form again and repeat your changes.";

    /// <summary>
    /// Everything stored that the person form writes: the person with their photos, marriages (with photos), children and nicknames, as one text.
    /// A form compares it with the one from when it was opened, so that saving never overwrites newer data with what it showed then.
    /// Null if there is no such person.
    /// </summary>
    public async Task<string?> GetPersonStateAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) is not { } person)
        {
            return null;
        }

        var marriages = await db.Marriages.AsNoTracking().Where(m => m.Person1Id == id || m.Person2Id == id).OrderBy(m => m.Id).ToListAsync();
        return JsonSerializer.Serialize(new
        {
            person,
            Photos = await db.Photos.Where(p => p.PersonId == id).OrderBy(p => p.Id).Select(p => new { p.Id, p.Position }).ToListAsync(),
            Marriages = marriages,
            MarriagePhotos = await db.MarriagePhotos.Where(p => p.Marriage!.Person1Id == id || p.Marriage.Person2Id == id)
                .OrderBy(p => p.Id).Select(p => new { p.Id, p.MarriageId, p.Position }).ToListAsync(),
            Children = await db.People.Where(p => p.FatherId == id || p.MotherId == id).OrderBy(p => p.Id).Select(p => new { p.Id, p.FatherId, p.MotherId }).ToListAsync(),
            Nicknames = await db.Nicknames.Where(n => n.PersonId == id).OrderBy(n => n.Id).Select(n => new { n.GroupId, n.Name }).ToListAsync(),
        });
    }

    /// <summary>Like <see cref="GetPersonStateAsync"/>, for the marriage form: the marriage and its photos.</summary>
    public async Task<string?> GetMarriageStateAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Marriages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id) is not { } marriage ? null : JsonSerializer.Serialize(new
        {
            marriage,
            Photos = await db.MarriagePhotos.Where(p => p.MarriageId == id).OrderBy(p => p.Id).Select(p => new { p.Id, p.Position }).ToListAsync(),
        });
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        // All or nothing: each statement would otherwise be saved on its own.
        await using var transaction = await db.Database.BeginTransactionAsync();
        // SQLite clears the children's references via ON DELETE SET NULL,
        // but EF only does so for loaded children: so detach them first.
        await db.People.Where(p => p.FatherId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.FatherId, (int?)null));
        await db.People.Where(p => p.MotherId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.MotherId, (int?)null));
        await db.Marriages.Where(m => m.Person1Id == id || m.Person2Id == id).ExecuteDeleteAsync();
        await db.Photos.Where(p => p.PersonId == id).ExecuteDeleteAsync();
        await db.GroupMembers.Where(m => m.PersonId == id).ExecuteDeleteAsync();
        await db.Nicknames.Where(n => n.PersonId == id).ExecuteDeleteAsync();
        await db.People.Where(p => p.Id == id).ExecuteDeleteAsync();
        await DeleteUnusedLastNamesAsync(db);
        await transaction.CommitAsync();
    }

    /// <summary>Above this size the person form warns that a photo is large.</summary>
    public const int LargePhotoBytes = 5 * 1024 * 1024;

    /// <summary>The largest photo that is taken at all, as it is kept in memory while the form is open.</summary>
    public const int MaxPhotoBytes = 20 * 1024 * 1024;

    /// <summary>JPEG files start with the bytes FF D8 FF, whatever their file name says.</summary>
    public static bool IsJpeg(ReadOnlySpan<byte> data) =>
        data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;

    /// <summary>The photo with when it was added, or null if there is no such photo (or its file is missing).</summary>
    public async Task<PhotoContent?> GetPhotoAsync(int photoId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await ContentAsync(db, await db.Photos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == photoId));
    }

    /// <summary>Like <see cref="GetPhotoAsync"/>, for a photo of a marriage.</summary>
    public async Task<PhotoContent?> GetMarriagePhotoAsync(int photoId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await ContentAsync(db, await db.MarriagePhotos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == photoId));
    }

    private static async Task<PhotoContent?> ContentAsync(FamilyTreeDbContext db, IPhoto? photo) =>
        photo is not null && PhotoFiles.FolderOf(db) is { } folder && await PhotoFiles.ReadAsync(folder, photo.FileName) is { } data
            ? new PhotoContent(data, photo.UpdatedAt)
            : null;

    /// <summary>The person's photos in their order, the main one first. Reads only the beginning of images not read before.</summary>
    public async Task<List<PhotoInfo>> GetPhotosAsync(int personId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await InfoAsync(db, await db.Photos.AsNoTracking().Where(p => p.PersonId == personId).ToListAsync(), p => p.PersonId);
    }

    /// <summary>The photos of a marriage in their order.</summary>
    public async Task<List<PhotoInfo>> GetMarriagePhotosAsync(int marriageId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await InfoAsync(db, await db.MarriagePhotos.AsNoTracking().Where(p => p.MarriageId == marriageId).ToListAsync(), p => p.MarriageId);
    }

    /// <summary>Everyone, also couples, with a photo whose file is missing.</summary>
    public async Task<List<MissingPhoto>> GetMissingPhotosAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return PhotoFiles.FolderOf(db) is { } folder ? await PhotoFiles.FindMissingAsync(db, folder) : [];
    }

    /// <summary>
    /// What the files of the person's photos say about themselves (size, camera, when and where taken), by photo id.
    /// Reads the beginning of each file; a photo whose file is missing is left out.
    /// </summary>
    public async Task<Dictionary<int, PhotoDetails>> GetPhotoDetailsAsync(int personId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await DetailsAsync(db, await db.Photos.AsNoTracking().Where(p => p.PersonId == personId).ToListAsync());
    }

    /// <summary>Like <see cref="GetPhotoDetailsAsync"/>, for the photos of a marriage.</summary>
    public async Task<Dictionary<int, PhotoDetails>> GetMarriagePhotoDetailsAsync(int marriageId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await DetailsAsync(db, await db.MarriagePhotos.AsNoTracking().Where(p => p.MarriageId == marriageId).ToListAsync());
    }

    private static async Task<Dictionary<int, PhotoDetails>> DetailsAsync(FamilyTreeDbContext db, IEnumerable<IPhoto> photos)
    {
        var result = new Dictionary<int, PhotoDetails>();
        if (PhotoFiles.FolderOf(db) is not { } folder)
        {
            return result;
        }

        foreach (var photo in photos)
        {
            if (await PhotoFiles.ReadHeadAsync(folder, photo.FileName, JpegMetadata.HeadBytes) is { } head)
            {
                result[photo.Id] = new PhotoDetails(new FileInfo(Path.Combine(folder, photo.FileName)).Length, JpegMetadata.Read(head));
            }
        }

        return result;
    }

    /// <summary>The photos of everyone who has some, by person id, the main one first. Reads only the beginning of images not read before.</summary>
    public async Task<Dictionary<int, List<PhotoInfo>>> GetPhotosOfAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return ByOwner(await InfoAsync(db, await db.Photos.AsNoTracking().ToListAsync(), p => p.PersonId));
    }

    /// <summary>The photos of all marriages that have some, by marriage id.</summary>
    public async Task<Dictionary<int, List<PhotoInfo>>> GetPhotosOfAllMarriagesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return ByOwner(await InfoAsync(db, await db.MarriagePhotos.AsNoTracking().ToListAsync(), p => p.MarriageId));
    }

    private static Dictionary<int, List<PhotoInfo>> ByOwner(List<PhotoInfo> photos) =>
        photos.GroupBy(p => p.OwnerId).ToDictionary(g => g.Key, g => g.ToList());

    /// <summary>The photos in their order with when they were taken or scanned, as far as they say so (see <see cref="JpegDate"/>).</summary>
    private async Task<List<PhotoInfo>> InfoAsync<T>(FamilyTreeDbContext db, List<T> photos, Func<T, int> ownerOf) where T : IPhoto
    {
        var folder = PhotoFiles.FolderOf(db);
        var result = new List<PhotoInfo>();
        foreach (var photo in photos.OrderBy(p => p.Position).ThenBy(p => p.Id))
        {
            if (!photoDates.TryGet(photo.FileName, out var created)
                && folder is not null && await PhotoFiles.ReadHeadAsync(folder, photo.FileName, JpegDate.HeadBytes) is { } head)
            {
                created = JpegDate.Read(head);
                photoDates.Set(photo.FileName, created);
            }

            result.Add(new PhotoInfo(photo.Id, ownerOf(photo), photo.UpdatedAt, created, photo is MarriagePhoto));
        }

        return result;
    }

    /// <summary>
    /// Sets the person's photos to <paramref name="photos"/>, in this order (the first is the main one): saved photos by their id,
    /// new ones by their JPEG. Saved photos not listed are removed. Returns an error message, or null.
    /// </summary>
    public async Task<string?> SetPhotosAsync(int personId, IReadOnlyList<PhotoSlot> photos)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return CheckNewPhotos(photos)
            ?? (!await db.People.AnyAsync(p => p.Id == personId) ? "This person does not exist." : null)
            ?? await SetPhotosAsync(db, await db.Photos.Where(p => p.PersonId == personId).ToListAsync(), photos,
                (time, position) => new PersonPhoto { PersonId = personId, UpdatedAt = time, Position = position });
    }

    /// <summary>Like <see cref="SetPhotosAsync(int, IReadOnlyList{PhotoSlot})"/>, for the photos of a marriage.</summary>
    public async Task<string?> SetMarriagePhotosAsync(int marriageId, IReadOnlyList<PhotoSlot> photos)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return CheckNewPhotos(photos)
            ?? (!await db.Marriages.AnyAsync(m => m.Id == marriageId) ? "This marriage or person does not exist." : null)
            ?? await SetPhotosAsync(db, await db.MarriagePhotos.Where(p => p.MarriageId == marriageId).ToListAsync(), photos,
                (time, position) => new MarriagePhoto { MarriageId = marriageId, UpdatedAt = time, Position = position });
    }

    private static string? CheckNewPhotos(IReadOnlyList<PhotoSlot> photos)
    {
        var added = photos.Where(p => p.Id is null).Select(p => p.Data ?? throw new ArgumentException("A new photo needs its image.", nameof(photos))).ToList();
        return added.Any(jpeg => !IsJpeg(jpeg)) ? "Please choose a JPEG image."
            : added.Any(jpeg => jpeg.Length > MaxPhotoBytes) ? "The photo is too large (at most 20 MB)."
            : null;
    }

    private static async Task<string?> SetPhotosAsync<T>(FamilyTreeDbContext db, List<T> before, IReadOnlyList<PhotoSlot> photos, Func<DateTime, int, T> create)
        where T : class, IPhoto
    {
        var saved = before.ToDictionary(p => p.Id);
        var folder = photos.All(p => p.Id is not null) ? null
            : PhotoFiles.FolderOf(db) ?? throw new InvalidOperationException("Photos need a database stored in a file.");

        // New photos get new files, each with its own time, as owner and time name the file.
        // Removed ones only lose their row: the file stays for undo until the next start (see PhotoFiles).
        var time = DateTime.UtcNow;
        var times = before.Select(p => p.UpdatedAt).ToHashSet();
        var position = 0;
        foreach (var slot in photos)
        {
            if (slot.Id is int id)
            {
                if (saved.Remove(id, out var photo))
                {
                    photo.Position = position++;
                }

                continue;
            }

            while (!times.Add(time))
            {
                time = time.AddTicks(1);
            }

            var added = create(time, position++);
            await PhotoFiles.WriteAsync(folder!, added.FileName, slot.Data!);
            db.Add(added);
        }

        db.RemoveRange(saved.Values);
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Those of <paramref name="all"/> who can be chosen as a child of <paramref name="personId"/>: not the person or one of their ancestors.</summary>
    public static List<Person> PossibleChildren(List<Person> all, int? personId)
    {
        if (personId is not int id)
        {
            return all;
        }

        var ancestors = Pedigree.Build(all.ToDictionary(p => p.Id), id).Select(a => a.Person.Id).ToHashSet();
        return all.Where(p => !ancestors.Contains(p.Id)).ToList();
    }

    /// <summary>
    /// Makes exactly the given people the children of <paramref name="personId"/>. New children get the person
    /// as father or mother, depending on <paramref name="sex"/>, and so do those who had them as the other one
    /// before the sex was changed; children left out lose their link to the person.
    /// Returns an error message, or null on success.
    /// </summary>
    public async Task<string?> SetChildrenAsync(int personId, Sex sex, IReadOnlyCollection<int> childIds)
    {
        var all = (await GetAllAsync()).ToDictionary(p => p.Id);
        var current = all.Values.Where(p => p.FatherId == personId || p.MotherId == personId).Select(p => p.Id).ToHashSet();
        var added = childIds.Where(id => !current.Contains(id)).Distinct().ToList();
        var removed = current.Where(id => !childIds.Contains(id)).ToList();
        // Linked as father, but the person is a woman now, or the other way round.
        var moved = sex == Sex.Unknown ? []
            : current.Where(id => childIds.Contains(id) && (sex == Sex.Male ? all[id].MotherId : all[id].FatherId) == personId).ToList();

        if (added.Count > 0 && sex == Sex.Unknown)
        {
            return "Please set the sex to male or female before adding children.";
        }

        if (added.Any(id => !all.ContainsKey(id)))
        {
            return "A selected child no longer exists.";
        }

        var ancestors = Pedigree.Build(all, personId).Select(a => a.Person.Id).ToHashSet();
        if (added.Any(ancestors.Contains))
        {
            return "A person cannot be a child of themselves or of their descendants.";
        }

        if (added.Concat(moved).Any(id => (sex == Sex.Male ? all[id].FatherId : all[id].MotherId) is not null))
        {
            return sex == Sex.Male ? "A selected child already has a father." : "A selected child already has a mother.";
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var changed = added.Concat(moved).Concat(removed).ToList();
        foreach (var child in await db.People.Where(p => changed.Contains(p.Id)).ToListAsync())
        {
            if (child.FatherId == personId)
            {
                child.FatherId = null;
            }

            if (child.MotherId == personId)
            {
                child.MotherId = null;
            }

            if (removed.Contains(child.Id))
            {
                continue;
            }

            if (sex == Sex.Male)
            {
                child.FatherId = personId;
            }
            else
            {
                child.MotherId = personId;
            }
        }

        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>
    /// Makes exactly the given people the spouses of <paramref name="personId"/>: marriages to people left out are
    /// removed, new spouses get a marriage without details. Returns an error message, or null on success.
    /// </summary>
    public async Task<string?> SetSpousesAsync(int personId, IReadOnlyCollection<int> spouseIds)
    {
        if (spouseIds.Contains(personId))
        {
            return "A person cannot marry themselves.";
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var marriages = await db.Marriages.Where(m => m.Person1Id == personId || m.Person2Id == personId).ToListAsync();
        var current = marriages.Select(m => m.SpouseOf(personId)).ToHashSet();
        var added = spouseIds.Where(id => !current.Contains(id)).Distinct().ToList();
        if (await db.People.CountAsync(p => added.Contains(p.Id)) != added.Count)
        {
            return "Please choose both spouses.";
        }

        db.Marriages.RemoveRange(marriages.Where(m => !spouseIds.Contains(m.SpouseOf(personId))));
        db.Marriages.AddRange(added.Select(id => new Marriage { Person1Id = personId, Person2Id = id }));
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>All last names, the most frequent ones (as last name or birth name) first, equally frequent ones in alphabetical order.</summary>
    public async Task<List<LastName>> GetLastNamesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var uses = (await db.People.Select(p => new { p.LastNameId, p.BirthNameId }).ToListAsync())
            .SelectMany(p => new[] { p.LastNameId, p.BirthNameId }).OfType<int>().CountBy(id => id).ToDictionary();
        // Sorted here: the database puts letters like Ä behind Z.
        return (await db.LastNames.AsNoTracking().ToListAsync())
            .OrderByDescending(n => uses.GetValueOrDefault(n.Id)).ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// Deletes the last names nobody has any more, e.g. a misspelled one after it was corrected, so that the forms do not offer them.
    /// Called last when a person was saved, as a new name is stored before the person who gets it.
    /// </summary>
    public async Task DeleteUnusedLastNamesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await DeleteUnusedLastNamesAsync(db);
    }

    private static Task<int> DeleteUnusedLastNamesAsync(FamilyTreeDbContext db) =>
        db.LastNames.Where(n => !db.People.Any(p => p.LastNameId == n.Id || p.BirthNameId == n.Id)).ExecuteDeleteAsync();

    /// <summary>All places recorded for a birth, a death or a marriage, each spelling once, the most frequent ones first, equally frequent ones in alphabetical order.</summary>
    public async Task<List<string>> GetPlacesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var places = await db.People.Select(p => p.BirthPlace)
            .Concat(db.People.Select(p => p.DeathPlace))
            .Concat(db.Marriages.Select(m => m.Place))
            .ToListAsync();
        return places.OfType<string>().Where(p => p.Length > 0).CountBy(p => p)
            .OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.CurrentCultureIgnoreCase).Select(p => p.Key).ToList();
    }

    /// <summary>Returns the id of the last name, adding it if it is new. Spelling is matched ignoring case.</summary>
    public async Task<int?> GetOrAddLastNameAsync(string? name)
    {
        name = NullIfBlank(name);
        if (name is null)
        {
            return null;
        }

        // Collapse inner whitespace, so that "van  der Berg" and "van der Berg" are the same name.
        name = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > LastName.MaxNameLength)
        {
            // The form does not take more.
            throw new ArgumentException("The last name is too long.", nameof(name));
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        // Compared here: the database ignores the case of A to Z only, but an import that of all letters.
        var names = await db.LastNames.AsNoTracking().ToListAsync();
        var existing = names.Find(n => n.Name == name) ?? names.Find(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing.Id;
        }

        var added = new LastName { Name = name };
        db.LastNames.Add(added);
        await db.SaveChangesAsync();
        return added.Id;
    }

    public async Task<List<Marriage>> GetAllMarriagesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Marriages.AsNoTracking().OrderBy(m => m.Id).ToListAsync();
    }

    public async Task<Marriage?> FindMarriageAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Marriages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id);
    }

    public async Task<List<Spouse>> GetSpousesAsync(int personId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var marriages = await db.Marriages.AsNoTracking()
            .Where(m => m.Person1Id == personId || m.Person2Id == personId)
            .OrderBy(m => m.Id)
            .ToListAsync();
        var spouseIds = marriages.Select(m => m.SpouseOf(personId)).ToList();
        var spouses = await WithNames(db.People).Where(p => spouseIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        return marriages.Select(m => new Spouse(m, spouses[m.SpouseOf(personId)])).ToList();
    }

    /// <summary>People who can be chosen as a spouse of <paramref name="personId"/> in the given marriage.</summary>
    public async Task<List<Person>> GetPossibleSpousesAsync(int personId, int marriageId = 0)
    {
        var all = await GetAllAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var married = (await db.Marriages.AsNoTracking()
                .Where(m => m.Id != marriageId && (m.Person1Id == personId || m.Person2Id == personId))
                .ToListAsync())
            .Select(m => m.SpouseOf(personId))
            .ToHashSet();
        return all.Where(p => p.Id != personId && !married.Contains(p.Id)).ToList();
    }

    /// <summary>Creates or updates a marriage. Returns an error message, or null on success.</summary>
    public async Task<string?> SaveMarriageAsync(Marriage marriage)
    {
        if (marriage.Person1Id == marriage.Person2Id)
        {
            return "A person cannot marry themselves.";
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var existing = await db.People.CountAsync(p => p.Id == marriage.Person1Id || p.Id == marriage.Person2Id);
        if (existing != 2)
        {
            return "Please choose both spouses.";
        }

        var duplicate = await db.Marriages.AnyAsync(m => m.Id != marriage.Id &&
            (m.Person1Id == marriage.Person1Id && m.Person2Id == marriage.Person2Id ||
             m.Person1Id == marriage.Person2Id && m.Person2Id == marriage.Person1Id));
        if (duplicate)
        {
            return "These two people are already recorded as spouses.";
        }

        var data = new Marriage
        {
            Id = marriage.Id,
            Person1Id = marriage.Person1Id,
            Person2Id = marriage.Person2Id,
            Date = NullIfBlank(marriage.Date),
            Place = NullIfBlank(marriage.Place),
            Divorced = marriage.Divorced,
            DivorceDate = marriage.Divorced ? NullIfBlank(marriage.DivorceDate) : null,
        };
        var stored = data.Id == 0 ? null : await db.Marriages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == data.Id);
        if (data.Id != 0 && stored is null)
        {
            // Removed in another tab.
            return "This marriage or person does not exist.";
        }

        if (!CheckDate(data.Date, stored?.Date, out var date))
        {
            return "Please check the date of marriage. Write it like 12 Mar 1850, Mar 1850, 1850, about 1850, before 1850 or between 1850 and 1860.";
        }

        if (!CheckDate(data.DivorceDate, stored?.DivorceDate, out var divorce))
        {
            return "Please check the date of divorce. Write it like 12 Mar 1850, Mar 1850, 1850, about 1850, before 1850 or between 1850 and 1860.";
        }

        data.Date = date;
        data.DivorceDate = divorce;

        if (data.Id == 0)
        {
            db.Marriages.Add(data);
        }
        else
        {
            db.Marriages.Update(data);
        }

        await db.SaveChangesAsync();
        marriage.Id = data.Id;
        return null;
    }

    public async Task DeleteMarriageAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Marriages.Where(m => m.Id == id).ExecuteDeleteAsync();
    }

    private async Task<string?> CheckParentsAsync(Person person)
    {
        if (person.FatherId is null && person.MotherId is null)
        {
            return null;
        }

        if (person.FatherId is not null && person.FatherId == person.MotherId)
        {
            return "Father and mother cannot be the same person.";
        }

        var all = await GetAllAsync();
        var ids = all.Select(p => p.Id).ToHashSet();
        if (person.FatherId is int f && !ids.Contains(f) || person.MotherId is int m && !ids.Contains(m))
        {
            return "A selected parent no longer exists.";
        }

        // Only new links: an old one that does not fit stays until someone corrects it, listed on the start page.
        var stored = all.Find(p => p.Id == person.Id);
        if (person.FatherId != stored?.FatherId && all.Find(p => p.Id == person.FatherId)?.Sex == Sex.Female)
        {
            return "A woman cannot be the father.";
        }

        if (person.MotherId != stored?.MotherId && all.Find(p => p.Id == person.MotherId)?.Sex == Sex.Male)
        {
            return "A man cannot be the mother.";
        }

        if (person.Id != 0)
        {
            var forbidden = Pedigree.Descendants(all, person.Id);
            forbidden.Add(person.Id);
            if (person.FatherId is int father && forbidden.Contains(father) || person.MotherId is int mother && forbidden.Contains(mother))
            {
                return "A person cannot be a parent of themselves or of their descendants.";
            }
        }

        return null;
    }

    /// <summary>
    /// Converts a typed date to the stored form. An unclear date is refused, unless it is the unchanged old
    /// value: dates from before the format was enforced stay until someone corrects them.
    /// </summary>
    private static bool CheckDate(string? text, string? stored, out string? value)
    {
        if (GenealogyDate.TryNormalize(text, out value))
        {
            return true;
        }

        return value == stored;
    }

    /// <summary>
    /// Dates that are not clearly readable, mostly entered before the date format was enforced.
    /// <paramref name="people"/>: everyone, if already loaded (with their names).
    /// </summary>
    public async Task<List<UnclearDate>> GetUnclearDatesAsync(IReadOnlyCollection<Person>? people = null)
    {
        var result = new List<UnclearDate>();
        people ??= await GetAllAsync();
        foreach (var p in people)
        {
            if (!GenealogyDate.IsValid(p.BirthDate))
            {
                result.Add(new(p.FullName, "Date of birth", p.BirthDate!, $"person/{p.Id}/edit"));
            }

            if (!GenealogyDate.IsValid(p.DeathDate))
            {
                result.Add(new(p.FullName, "Date of death", p.DeathDate!, $"person/{p.Id}/edit"));
            }
        }

        var names = people.ToDictionary(p => p.Id, p => p.FullName);
        foreach (var m in await GetAllMarriagesAsync())
        {
            var couple = $"{names.GetValueOrDefault(m.Person1Id)} & {names.GetValueOrDefault(m.Person2Id)}";
            if (!GenealogyDate.IsValid(m.Date))
            {
                result.Add(new(couple, "Date of marriage", m.Date!, $"marriage/{m.Id}/edit?personId={m.Person1Id}"));
            }

            if (!GenealogyDate.IsValid(m.DivorceDate))
            {
                result.Add(new(couple, "Date of divorce", m.DivorceDate!, $"marriage/{m.Id}/edit?personId={m.Person1Id}"));
            }
        }

        return result;
    }

    private static Person Copy(Person p)
    {
        var firstNames = Person.CleanFirstNames(p.FirstNames);
        return new()
        {
            Id = p.Id,
            FirstNames = firstNames,
            MainFirstName = Person.CleanMainFirstName(firstNames, p.MainFirstName),
            FirstNameCertainties = Person.CleanFirstNameCertainties(p.FirstNames, p.FirstNameCertainties),
            Certainty = p.CleanCertainty(),
            LastNameId = p.LastNameId,
            BirthNameId = p.BirthNameId,
            Sex = p.Sex,
            BirthDate = NullIfBlank(p.BirthDate),
            BirthPlace = NullIfBlank(p.BirthPlace),
            DeathDate = NullIfBlank(p.DeathDate),
            DeathPlace = NullIfBlank(p.DeathPlace),
            Notes = NullIfBlank(p.Notes),
            FatherId = p.FatherId,
            MotherId = p.MotherId,
        };
    }

    private static IQueryable<Person> WithNames(IQueryable<Person> people) =>
        people.AsNoTracking().Include(p => p.LastName).Include(p => p.BirthName);

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
