using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// What a JPEG file says about itself: its size in pixels (from the frame header, turned as the EXIF orientation says),
/// and from the EXIF data a camera or scanner writes when it was taken or scanned, the camera, the software and where it was taken.
/// Every part is null when the file does not have it or it is unreadable.
/// </summary>
public sealed record JpegMetadata(
    int? Width, int? Height, DateOnly? Taken, TimeOnly? TakenTime, DateOnly? Scanned,
    string? Camera, string? Software, double? Latitude, double? Longitude)
{
    /// <summary>How much of the beginning of a file is read: EXIF and the frame header come before the image data.</summary>
    public const int HeadBytes = 192 * 1024;

    private static readonly JpegMetadata None = new(null, null, null, null, null, null, null, null, null);

    /// <summary>Whether the file has any of the EXIF data, apart from its size.</summary>
    public bool HasExif => Taken is not null || Scanned is not null || Camera is not null || Software is not null || Latitude is not null;

    // Tags of the main directory.
    private const int MakeTag = 0x010F;
    private const int ModelTag = 0x0110;
    private const int OrientationTag = 0x0112;
    private const int SoftwareTag = 0x0131;
    private const int ExifTag = 0x8769;
    private const int GpsTag = 0x8825;

    // Tags of the EXIF directory.
    private const int TakenTag = 0x9003;
    private const int DigitizedTag = 0x9004;

    // Tags of the GPS directory.
    private const int LatitudeRefTag = 1;
    private const int LatitudeTag = 2;
    private const int LongitudeRefTag = 3;
    private const int LongitudeTag = 4;

    /// <summary>Reads the file, of which the first <see cref="HeadBytes"/> are enough.</summary>
    public static JpegMetadata Read(ReadOnlySpan<byte> jpeg)
    {
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
        {
            return None;
        }

        var result = None;
        var turned = false;
        var exifRead = false;
        (int Width, int Height)? size = null;

        // Segments: FF, kind, length in two bytes including themselves, content. They end where the image starts (DA).
        var position = 2;
        while (position + 4 <= jpeg.Length && jpeg[position] == 0xFF && jpeg[position + 1] != 0xDA)
        {
            var kind = jpeg[position + 1];
            if (kind == 0xFF)
            {
                // Any number of FF may stand before a segment as padding.
                position++;
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(position + 2)..]);
            if (length < 2)
            {
                break;
            }

            var content = jpeg[(position + 4)..Math.Min(position + 2 + length, jpeg.Length)];
            if (kind == 0xE1 && content.StartsWith("Exif\0\0"u8) && !exifRead)
            {
                (result, turned) = ReadTiff(content[6..]);
                exifRead = true;
            }
            else if (IsFrameHeader(kind) && content.Length >= 5)
            {
                // Precision, then height and width.
                size = (BinaryPrimitives.ReadUInt16BigEndian(content[3..]), BinaryPrimitives.ReadUInt16BigEndian(content[1..]));
            }

            position += 2 + length;
        }

        if (size is not { } s)
        {
            return result;
        }

        // Orientations 5 to 8 turn the picture by a quarter.
        return turned ? result with { Width = s.Height, Height = s.Width } : result with { Width = s.Width, Height = s.Height };
    }

    /// <summary>Start of frame: C0 to CF, apart from C4 (Huffman tables), C8 (reserved) and CC (arithmetic coding).</summary>
    private static bool IsFrameHeader(byte kind) => kind is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;

    /// <summary>
    /// EXIF data has the structure of a TIFF file: directories of entries with 12 bytes each.
    /// Also returns whether the picture is turned by a quarter (orientations 5 to 8), so that width and height are to be swapped.
    /// </summary>
    private static (JpegMetadata Metadata, bool Turned) ReadTiff(ReadOnlySpan<byte> tiff)
    {
        var little = tiff.StartsWith("II"u8);
        if (!little && !tiff.StartsWith("MM"u8) || Number(tiff, 4, little) is not { } main)
        {
            return (None, false);
        }

        var make = Text(tiff, Find(tiff, main, MakeTag, little), little);
        var model = Text(tiff, Find(tiff, main, ModelTag, little), little);
        var orientation = Find(tiff, main, OrientationTag, little) is { } o ? Short(tiff, o + 8, little) : null;

        DateOnly? taken = null, scanned = null;
        TimeOnly? takenTime = null;
        if (Find(tiff, main, ExifTag, little) is { } e && Number(tiff, e + 8, little) is { } exif)
        {
            (taken, takenTime) = DateTime(Text(tiff, Find(tiff, exif, TakenTag, little), little));
            scanned = DateTime(Text(tiff, Find(tiff, exif, DigitizedTag, little), little)).Date;
        }

        double? latitude = null, longitude = null;
        if (Find(tiff, main, GpsTag, little) is { } g && Number(tiff, g + 8, little) is { } gps)
        {
            latitude = Coordinate(tiff, gps, LatitudeTag, LatitudeRefTag, "S", 90, little);
            longitude = Coordinate(tiff, gps, LongitudeTag, LongitudeRefTag, "W", 180, little);
            if (latitude is null || longitude is null)
            {
                latitude = longitude = null;
            }
        }

        var metadata = new JpegMetadata(null, null, taken, takenTime, scanned, CameraName(make, model),
            Text(tiff, Find(tiff, main, SoftwareTag, little), little), latitude, longitude);
        return (metadata, orientation is >= 5 and <= 8);
    }

    /// <summary>The model, with the maker in front unless the model starts with it already ("Canon" and "Canon EOS 5D").</summary>
    private static string? CameraName(string? make, string? model)
    {
        if (model is null)
        {
            return make;
        }

        var maker = make?.Split(' ')[0];
        return string.IsNullOrEmpty(maker) || model.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? model : $"{make} {model}";
    }

    /// <summary>A date entry, a text such as "1985:07:14 12:30:00"; the time only if it is readable too.</summary>
    private static (DateOnly? Date, TimeOnly? Time) DateTime(string? text)
    {
        if (text is null || text.Length < 10
            || !DateOnly.TryParseExact(text[..10], "yyyy:MM:dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return (null, null);
        }

        return text.Length >= 19 && TimeOnly.TryParseExact(text[11..19], "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? (date, time)
            : (date, null);
    }

    /// <summary>Degrees, minutes and seconds as three fractions, negative to the south or west; null above <paramref name="max"/> degrees.</summary>
    private static double? Coordinate(ReadOnlySpan<byte> tiff, long gps, int tag, int refTag, string negative, int max, bool little)
    {
        if (Find(tiff, gps, tag, little) is not { } entry || Number(tiff, entry + 8, little) is not { } at)
        {
            return null;
        }

        var value = 0.0;
        for (var i = 0; i < 3; i++)
        {
            if (Number(tiff, at + i * 8, little) is not { } numerator || Number(tiff, at + i * 8 + 4, little) is not { } denominator)
            {
                return null;
            }

            if (i == 0 && denominator == 0)
            {
                // Phones that are not to tell the place write 0/0, which is not the place at 0 degrees.
                return null;
            }

            value += denominator == 0 ? 0 : (double)numerator / denominator / Math.Pow(60, i);
        }

        var direction = Text(tiff, Find(tiff, gps, refTag, little), little);
        return value >= 0 && value <= max ? (direction == negative ? -value : value) : null;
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

    /// <summary>A text entry: up to four bytes in the entry itself, longer ones stored elsewhere. It ends at the first zero byte; some cameras leave a rest behind it. Null if empty.</summary>
    private static string? Text(ReadOnlySpan<byte> tiff, long? entry, bool little)
    {
        if (entry is not { } at || Number(tiff, at + 4, little) is not { } count || count is 0 or > 1000)
        {
            return null;
        }

        var start = count <= 4 ? at + 8 : Number(tiff, at + 8, little) ?? tiff.Length;
        if (start + count > tiff.Length)
        {
            return null;
        }

        var text = Encoding.ASCII.GetString(tiff.Slice((int)start, (int)count)).Split('\0')[0].Trim();
        return text.Length == 0 || text.Any(char.IsControl) ? null : text;
    }

    private static int? Short(ReadOnlySpan<byte> tiff, long at, bool little)
    {
        if (at < 0 || at + 2 > tiff.Length)
        {
            return null;
        }

        var bytes = tiff[(int)at..];
        return little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
    }

    private static long? Number(ReadOnlySpan<byte> tiff, long at, bool little)
    {
        if (at < 0 || at + 4 > tiff.Length)
        {
            return null;
        }

        var bytes = tiff[(int)at..];
        return little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }
}
