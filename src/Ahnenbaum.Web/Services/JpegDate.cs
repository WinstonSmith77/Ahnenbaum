namespace Ahnenbaum.Web.Services;

/// <summary>
/// Reads when a photo was taken from the EXIF data a camera puts into a JPEG file, or else when it was scanned (see <see cref="JpegMetadata"/>).
/// The date of the last change, which EXIF also has, is not used: editing programs set it.
/// </summary>
public static class JpegDate
{
    /// <summary>How much of the beginning of a file is needed: EXIF is one of its first segments, each with at most 64 KB.</summary>
    public const int HeadBytes = 80 * 1024;

    /// <summary>The date in the file, of which the beginning is enough; null if there is none or it is unreadable.</summary>
    public static DateOnly? Read(ReadOnlySpan<byte> jpeg)
    {
        var metadata = JpegMetadata.Read(jpeg);
        return metadata.Taken ?? metadata.Scanned;
    }
}
