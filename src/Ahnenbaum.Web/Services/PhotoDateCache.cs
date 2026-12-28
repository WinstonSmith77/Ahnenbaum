using System.Collections.Concurrent;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// When each photo was taken, as read from its EXIF data (see <see cref="JpegDate"/>), kept in memory while the app runs,
/// so that the images need not be read on each view. Each photo is known by the name of its file:
/// a replaced photo (also by undo, import or restore) has another one and is read again.
/// </summary>
public sealed class PhotoDateCache
{
    private readonly ConcurrentDictionary<string, DateOnly?> dates = new(StringComparer.Ordinal);

    public bool TryGet(string fileName, out DateOnly? date) => dates.TryGetValue(fileName, out date);

    public void Set(string fileName, DateOnly? date) => dates[fileName] = date;
}
