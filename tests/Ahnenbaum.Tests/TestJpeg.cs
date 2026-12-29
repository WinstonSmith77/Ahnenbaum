using System.Buffers.Binary;
using System.Text;

namespace Ahnenbaum.Tests;

/// <summary>Makes made-up JPEG files with EXIF data.</summary>
internal static class TestJpeg
{
    /// <summary>The smallest thing the app takes for a photo; add bytes to get another one: <c>[.. TestJpeg.Small, 9]</c>.</summary>
    public static readonly byte[] Small = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    /// <summary>A file whose EXIF data has only the given dates, e.g. (0x9003, "1985:07:14 12:30:00").</summary>
    public static byte[] WithDates(bool little, params (int Tag, string Text)[] dates) =>
        Create(little, null, [], dates.ToDictionary(d => d.Tag, d => (object)d.Text));

    /// <summary>
    /// The beginning of a made-up JPEG file: an EXIF segment with the given entries of the main, EXIF and GPS directories
    /// (texts, numbers as SHORT, or three fractions as degrees, minutes and seconds), then a frame header of the given size.
    /// </summary>
    public static byte[] Create(bool little, (int Width, int Height)? size,
        Dictionary<int, object> main, Dictionary<int, object>? exif = null, Dictionary<int, object>? gps = null)
    {
        var directories = new List<Dictionary<int, object>> { new(main) };
        if (exif is not null)
        {
            directories.Add(exif);
        }

        if (gps is not null)
        {
            directories.Add(gps);
        }

        // The pointers to the EXIF and GPS directories are entries of the main one; their places are known once all sizes are.
        var offsets = new List<int>();
        var place = 8;
        var counts = directories.Select((d, i) => d.Count + (i == 0 ? (exif is null ? 0 : 1) + (gps is null ? 0 : 1) : 0)).ToList();
        foreach (var count in counts)
        {
            offsets.Add(place);
            place += 2 + count * 12 + 4;
        }

        if (exif is not null)
        {
            directories[0][0x8769] = new Pointer(offsets[1]);
        }

        if (gps is not null)
        {
            directories[0][0x8825] = new Pointer(offsets[^1]);
        }

        var tiff = new List<byte>(little ? "II"u8.ToArray() : "MM"u8.ToArray());
        var data = new List<byte>();
        var dataStart = place;
        void Put(List<byte> to, long value, int bytes)
        {
            var b = new byte[bytes];
            if (bytes == 2)
            {
                if (little) { BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)value); } else { BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)value); }
            }
            else if (little) { BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)value); } else { BinaryPrimitives.WriteUInt32BigEndian(b, (uint)value); }

            to.AddRange(b);
        }

        Put(tiff, 42, 2);
        Put(tiff, 8, 4);
        foreach (var directory in directories)
        {
            Put(tiff, directory.Count, 2);
            foreach (var (tag, value) in directory)
            {
                Put(tiff, tag, 2);
                switch (value)
                {
                    case string text:
                        var bytes = Encoding.ASCII.GetBytes(text + "\0");
                        Put(tiff, 2, 2);
                        Put(tiff, bytes.Length, 4);
                        if (bytes.Length <= 4)
                        {
                            tiff.AddRange(bytes.Concat(new byte[4 - bytes.Length]));
                        }
                        else
                        {
                            Put(tiff, dataStart + data.Count, 4);
                            data.AddRange(bytes);
                        }

                        break;
                    case ushort number:
                        Put(tiff, 3, 2);
                        Put(tiff, 1, 4);
                        Put(tiff, number, 2);
                        Put(tiff, 0, 2);
                        break;
                    case double[] parts:
                        Put(tiff, 5, 2);
                        Put(tiff, parts.Length, 4);
                        Put(tiff, dataStart + data.Count, 4);
                        foreach (var part in parts)
                        {
                            // NaN stands for 0/0.
                            Put(data, double.IsNaN(part) ? 0 : (long)Math.Round(part * 1000), 4);
                            Put(data, double.IsNaN(part) ? 0 : 1000, 4);
                        }

                        break;
                    case Pointer pointer:
                        Put(tiff, 4, 2);
                        Put(tiff, 1, 4);
                        Put(tiff, pointer.Offset, 4);
                        break;
                    default:
                        throw new ArgumentException($"Unknown value {value}", nameof(main));
                }
            }

            Put(tiff, 0, 4);
        }

        tiff.AddRange(data);
        byte[] app1 = [.. "Exif\0\0"u8.ToArray(), .. tiff];
        var jpeg = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1, (byte)((app1.Length + 2) >> 8), (byte)((app1.Length + 2) & 0xFF) };
        jpeg.AddRange(app1);
        if (size is { } s)
        {
            // Frame header (baseline): precision, height, width, one component.
            jpeg.AddRange([0xFF, 0xC0, 0, 11, 8, (byte)(s.Height >> 8), (byte)s.Height, (byte)(s.Width >> 8), (byte)s.Width, 1, 1, 0x11, 0]);
        }

        jpeg.AddRange([0xFF, 0xDA, 0, 2]);
        return [.. jpeg];
    }

    private sealed record Pointer(int Offset);
}
