using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// Reads when a photo was taken from the EXIF data a camera puts into a JPEG file, or else when it was scanned.
/// The date of the last change, which EXIF also has, is not used: editing programs set it.
/// </summary>
public static class JpegDate
{
    /// <summary>How much of the beginning of a file is needed: EXIF is one of its first segments, each with at most 64 KB.</summary>
    public const int HeadBytes = 80 * 1024;

    private const int ExifTag = 0x8769;
    private const int TakenTag = 0x9003;
    private const int DigitizedTag = 0x9004;

    /// <summary>The date in the file, of which the beginning is enough; null if there is none or it is unreadable.</summary>
    public static DateOnly? Read(ReadOnlySpan<byte> jpeg)
    {
        // Segments: FF, kind, length in two bytes including themselves, content. They end where the image starts (DA).
        var position = 2;
        while (position + 4 <= jpeg.Length && jpeg[position] == 0xFF && jpeg[position + 1] != 0xDA)
        {
            var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(position + 2)..]);
            if (length < 2)
            {
                return null;
            }

            var content = jpeg[(position + 4)..Math.Min(position + 2 + length, jpeg.Length)];
            if (jpeg[position + 1] == 0xE1 && content.StartsWith("Exif\0\0"u8))
            {
                return ReadTiff(content[6..]);
            }

            position += 2 + length;
        }

        return null;
    }

    /// <summary>EXIF data has the structure of a TIFF file: directories of entries with 12 bytes each.</summary>
    private static DateOnly? ReadTiff(ReadOnlySpan<byte> tiff)
    {
        var little = tiff.StartsWith("II"u8);
        if (!little && !tiff.StartsWith("MM"u8))
        {
            return null;
        }

        if (Number(tiff, 4, little) is not { } main || Find(tiff, main, ExifTag, little) is not { } entry ||
            Number(tiff, entry + 8, little) is not { } exif)
        {
            return null;
        }

        return Date(tiff, Find(tiff, exif, TakenTag, little), little) ?? Date(tiff, Find(tiff, exif, DigitizedTag, little), little);
    }

    /// <summary>The position of the entry with the tag in the directory, or null.</summary>
    private static long? Find(ReadOnlySpan<byte> tiff, long directory, int tag, bool little)
    {
        var count = Short(tiff, directory, little) ?? 0;
        for (var i = 0; i < count; i++)
        {
            var entry = directory + 2 + i * 12L;
            if (Short(tiff, entry, little) == tag)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>The value of a date entry, a text such as "1985:07:14 12:30:00" stored elsewhere.</summary>
    private static DateOnly? Date(ReadOnlySpan<byte> tiff, long? entry, bool little)
    {
        const int length = 10;
        if (entry is not { } at || Number(tiff, at + 8, little) is not { } start || start + length > tiff.Length)
        {
            return null;
        }

        var text = Encoding.ASCII.GetString(tiff.Slice((int)start, length));
        return DateOnly.TryParseExact(text, "yyyy:MM:dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    private static int? Short(ReadOnlySpan<byte> tiff, long at, bool little)
    {
        if (at + 2 > tiff.Length)
        {
            return null;
        }

        var bytes = tiff[(int)at..];
        return little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
    }

    private static long? Number(ReadOnlySpan<byte> tiff, long at, bool little)
    {
        if (at + 4 > tiff.Length)
        {
            return null;
        }

        var bytes = tiff[(int)at..];
        return little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }
}
