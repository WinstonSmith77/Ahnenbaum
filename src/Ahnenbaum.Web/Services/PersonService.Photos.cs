using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>A photo as a JPEG, with when it was added.</summary>
public record PhotoContent(byte[] Data, DateTime UpdatedAt);

/// <summary>A saved photo of a person or, with <see cref="OfMarriage"/>, of a marriage (the owner), without its image: when it was added, when it was taken or scanned, if its file says so, and the date entered for it, which goes first.</summary>
public record PhotoInfo(int Id, int OwnerId, DateTime UpdatedAt, DateOnly? Created, bool OfMarriage = false, string? Date = null)
{
    /// <summary>Where the browser gets it; the time makes a new address for a different picture under the same id (after an import).</summary>
    public string Url => $"photos/{(OfMarriage ? "marriage/" : "")}{Id}?v={UpdatedAt.Ticks}";

    /// <summary>The same picture made smaller, for the family tree and miniatures (see <see cref="SmallPhotos"/>).</summary>
    public string SmallUrl => $"{Url}&small=true";
}

/// <summary>The size of a photo file in bytes and what the file says about itself.</summary>
public record PhotoDetails(long Bytes, JpegMetadata Metadata)
{
    public static PhotoDetails Of(byte[] jpeg) => new(jpeg.Length, JpegMetadata.Read(jpeg));
}

/// <summary>One of the photos given to <see cref="PersonService.SetPhotosAsync"/>: a saved one by its id, or a new one by its JPEG.</summary>
public record PhotoSlot(int? Id, byte[]? Data, string? Date = null);

/// <summary>The photos of people and marriages.</summary>
public partial class PersonService
{
    // Without a shared cache (e.g. in tests) the dates are read each time.
    private readonly PhotoDateCache photoDates = photoDates ?? new();

    /// <summary>Above this size the person form warns that a photo is large.</summary>
    public const int LargePhotoBytes = 5 * 1024 * 1024;

    /// <summary>The largest photo that is taken at all, as it is kept in memory while the form is open.</summary>
    public const int MaxPhotoBytes = 20 * 1024 * 1024;

    /// <summary>JPEG files start with the bytes FF D8 FF, whatever their file name says.</summary>
    public static bool IsJpeg(ReadOnlySpan<byte> data) =>
        data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;

    /// <summary>The photo with when it was added, or null if there is no such photo (or its file is missing). <paramref name="small"/>: made smaller, if it is large.</summary>
    public async Task<PhotoContent?> GetPhotoAsync(int photoId, bool small = false)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await ContentAsync(db, await db.Photos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == photoId), small);
    }

    /// <summary>Like <see cref="GetPhotoAsync"/>, for a photo of a marriage.</summary>
    public async Task<PhotoContent?> GetMarriagePhotoAsync(int photoId, bool small = false)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await ContentAsync(db, await db.MarriagePhotos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == photoId), small);
    }

    private async Task<PhotoContent?> ContentAsync(FamilyTreeDbContext db, IPhoto? photo, bool small)
    {
        if (photo is null || PhotoFiles.FolderOf(db) is not { } folder)
        {
            return null;
        }

        Task<byte[]?> ReadAsync() => PhotoFiles.ReadAsync(folder, photo.FileName);
        var data = (small && smallPhotos is not null ? await smallPhotos.GetAsync(photo.FileName, ReadAsync) : null) ?? await ReadAsync();
        return data is null ? null : new PhotoContent(data, photo.UpdatedAt);
    }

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
                && folder is not null && await PhotoFiles.ReadHeadAsync(folder, photo.FileName, JpegMetadata.HeadBytes) is { } head)
            {
                created = JpegDate.Read(head);
                photoDates.Set(photo.FileName, created);
            }

            result.Add(new PhotoInfo(photo.Id, ownerOf(photo), photo.UpdatedAt, created, photo is MarriagePhoto, photo.DateTaken));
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
                () => PhotoNames.OfPersonAsync(db, personId),
                (time, position) => new PersonPhoto { PersonId = personId, UpdatedAt = time, Position = position });
    }

    /// <summary>Like <see cref="SetPhotosAsync(int, IReadOnlyList{PhotoSlot})"/>, for the photos of a marriage.</summary>
    public async Task<string?> SetMarriagePhotosAsync(int marriageId, IReadOnlyList<PhotoSlot> photos)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return CheckNewPhotos(photos)
            ?? (!await db.Marriages.AnyAsync(m => m.Id == marriageId) ? "This marriage or person does not exist." : null)
            ?? await SetPhotosAsync(db, await db.MarriagePhotos.Where(p => p.MarriageId == marriageId).ToListAsync(), photos,
                () => PhotoNames.OfMarriageAsync(db, marriageId),
                (time, position) => new MarriagePhoto { MarriageId = marriageId, UpdatedAt = time, Position = position });
    }

    private static string? CheckNewPhotos(IReadOnlyList<PhotoSlot> photos)
    {
        var added = photos.Where(p => p.Id is null).Select(p => p.Data ?? throw new ArgumentException("A new photo needs its image.", nameof(photos))).ToList();
        return added.Any(jpeg => !IsJpeg(jpeg)) ? "Please choose a JPEG image."
            : added.Any(jpeg => jpeg.Length > MaxPhotoBytes) ? "The photo is too large (at most 20 MB)."
            : photos.Any(p => p.Date?.Length > Person.MaxDateLength) ? "Please check the date of the photo. Write it like 12 Mar 1987, Mar 1987, 1987, about 1987, before 1987 or between 1980 and 1990."
            : null;
    }

    private static async Task<string?> SetPhotosAsync<T>(FamilyTreeDbContext db, List<T> before, IReadOnlyList<PhotoSlot> photos, Func<Task<string>> nameOf, Func<DateTime, int, T> create)
        where T : class, IPhoto
    {
        var saved = before.ToDictionary(p => p.Id);
        var folder = photos.All(p => p.Id is not null) ? null
            : PhotoFiles.FolderOf(db) ?? throw new InvalidOperationException("Photos need a database stored in a file.");

        // New photos get new files, each with its own time, each named after its owner (see PhotoNames).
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
                    photo.DateTaken = slot.Date;
                }

                continue;
            }

            while (!times.Add(time))
            {
                time = time.AddTicks(1);
            }

            var added = create(time, position++);
            added.DateTaken = slot.Date;
            added.SavedName = PhotoNames.Free(folder!, await nameOf());
            await PhotoFiles.WriteAsync(folder!, added.FileName, slot.Data!);
            db.Add(added);
        }

        db.RemoveRange(saved.Values);
        await db.SaveChangesAsync();
        return null;
    }
}
