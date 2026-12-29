namespace Ahnenbaum.Web.Services;

/// <summary>
/// Reads when a photo was taken from the EXIF data a camera puts into a JPEG file, or else when it was scanned (see <see cref="JpegMetadata"/>).
/// The date of the last change, which EXIF also has, is not used: editing programs set it.
/// </summary>
public static class JpegDate
{
    /// <summary>The date in the file, of which the first <see cref="JpegMetadata.HeadBytes"/> are enough; null if there is none or it is unreadable.</summary>
    public static DateOnly? Read(ReadOnlySpan<byte> jpeg)
    {
        var metadata = JpegMetadata.Read(jpeg);
        return metadata.Taken ?? metadata.Scanned;
    }
}
