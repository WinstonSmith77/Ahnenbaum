using System.Collections.Concurrent;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// When each photo was taken, as read from its EXIF data (see <see cref="JpegDate"/>), kept in memory while the app runs,
/// so that the images need not be read on each view. An entry counts only for the photo saved at that time:
/// a replaced photo (also by undo, import or restore) has another <c>UpdatedAt</c> and is read again.
/// </summary>
public sealed class PhotoDateCache
{
    private readonly ConcurrentDictionary<int, (DateTime UpdatedAt, DateOnly? Date)> dates = new();

    public bool TryGet(int personId, DateTime updatedAt, out DateOnly? date)
    {
        if (dates.TryGetValue(personId, out var entry) && entry.UpdatedAt == updatedAt)
        {
            date = entry.Date;
            return true;
        }

        date = null;
        return false;
    }

    public void Set(int personId, DateTime updatedAt, DateOnly? date) => dates[personId] = (updatedAt, date);
}
