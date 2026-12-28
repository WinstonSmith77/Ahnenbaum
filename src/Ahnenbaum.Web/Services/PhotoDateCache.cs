using System.Collections.Concurrent;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// When each photo was taken, as read from its EXIF data (see <see cref="JpegDate"/>), kept in memory while the app runs,
/// so that the images need not be read on each view. Person and time name a photo, so each of several photos has its own entry:
/// a replaced photo (also by undo, import or restore) has another <c>UpdatedAt</c> and is read again.
/// </summary>
public sealed class PhotoDateCache
{
    private readonly ConcurrentDictionary<(int PersonId, DateTime UpdatedAt), DateOnly?> dates = new();

    public bool TryGet(int personId, DateTime updatedAt, out DateOnly? date) => dates.TryGetValue((personId, updatedAt), out date);

    public void Set(int personId, DateTime updatedAt, DateOnly? date) => dates[(personId, updatedAt)] = date;
}
