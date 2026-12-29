using System.Buffers.Binary;
using System.Text;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public sealed class JpegMetadataTests
{
    /// <summary>
    /// The beginning of a made-up JPEG file: an EXIF segment with the given entries of the main, EXIF and GPS directories
    /// (texts, numbers as SHORT, or three fractions as degrees, minutes and seconds), then a frame header of the given size.
    /// </summary>
    internal static byte[] Jpeg(bool little, (int Width, int Height)? size,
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_size_dates_camera_software_and_place(bool little)
    {
        var jpeg = Jpeg(little, (3000, 2000),
            new() { [0x010F] = "Canon", [0x0110] = "Canon EOS 5D", [0x0131] = "GIMP 2.10" },
            new() { [0x9003] = "1985:07:14 12:30:45", [0x9004] = "2001:03:03 10:00:00" },
            new() { [1] = "N", [2] = new[] { 52.0, 31.0, 12.0 }, [3] = "W", [4] = new[] { 13.0, 24.0, 18.0 } });

        var m = JpegMetadata.Read(jpeg);

        Assert.Equal((3000, 2000), (m.Width, m.Height));
        Assert.Equal((new DateOnly(1985, 7, 14), new TimeOnly(12, 30, 45)), (m.Taken, m.TakenTime));
        Assert.Equal(new DateOnly(2001, 3, 3), m.Scanned);
        Assert.Equal("Canon EOS 5D", m.Camera);
        Assert.Equal("GIMP 2.10", m.Software);
        Assert.Equal(52.52, m.Latitude!.Value, 4);
        Assert.Equal(-13.405, m.Longitude!.Value, 4);
        Assert.True(m.HasExif);
    }

    [Fact]
    public void Puts_the_maker_in_front_of_a_model_without_it()
    {
        var m = JpegMetadata.Read(Jpeg(true, null, new() { [0x010F] = "NIKON CORPORATION", [0x0110] = "D90" }));
        Assert.Equal("NIKON CORPORATION D90", m.Camera);

        Assert.Equal("NIKON D90", JpegMetadata.Read(Jpeg(true, null, new() { [0x010F] = "NIKON CORPORATION", [0x0110] = "NIKON D90" })).Camera);
        Assert.Equal("Fuji", JpegMetadata.Read(Jpeg(true, null, new() { [0x010F] = "Fuji" })).Camera);
    }

    [Fact]
    public void Swaps_width_and_height_of_a_picture_turned_by_a_quarter()
    {
        var turned = JpegMetadata.Read(Jpeg(false, (4000, 3000), new() { [0x0112] = (ushort)6 }));
        var upright = JpegMetadata.Read(Jpeg(false, (4000, 3000), new() { [0x0112] = (ushort)1 }));

        Assert.Equal((3000, 4000), (turned.Width, turned.Height));
        Assert.Equal((4000, 3000), (upright.Width, upright.Height));
    }

    [Fact]
    public void A_scan_has_only_a_date_and_a_date_without_time_is_kept()
    {
        var scan = JpegMetadata.Read(Jpeg(true, null, [], new() { [0x9004] = "2001:03:03 10:00:00" }));
        Assert.Equal((null, new DateOnly(2001, 3, 3)), (scan.Taken, scan.Scanned));

        var noTime = JpegMetadata.Read(Jpeg(true, null, [], new() { [0x9003] = "1985:07:14" }));
        Assert.Equal((new DateOnly(1985, 7, 14), null), (noTime.Taken, noTime.TakenTime));
    }

    [Fact]
    public void Without_EXIF_knows_only_the_size()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xC0, 0, 11, 8, 0, 100, 0, 200, 1, 1, 0x11, 0, 0xFF, 0xDA, 0, 2];

        var m = JpegMetadata.Read(jpeg);

        Assert.Equal((200, 100), (m.Width, m.Height));
        Assert.False(m.HasExif);
    }

    [Fact]
    public void A_place_needs_both_coordinates()
    {
        var m = JpegMetadata.Read(Jpeg(true, null, [], gps: new() { [1] = "N", [2] = new[] { 52.0, 31.0, 12.0 } }));

        Assert.Null(m.Latitude);
        Assert.Null(m.Longitude);
    }

    [Fact]
    public void Empty_coordinates_are_no_place()
    {
        double[] empty = [double.NaN, double.NaN, double.NaN];
        var m = JpegMetadata.Read(Jpeg(true, null, [], gps: new() { [1] = "N", [2] = empty, [3] = "E", [4] = empty }));

        Assert.Null(m.Latitude);
        Assert.False(m.HasExif);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE1, 0, 1 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE1, 0, 20, 0x45, 0x78, 0x69, 0x66, 0, 0, 0x49, 0x49, 42, 0, 0xFF, 0xFF, 0xFF, 0x7F })]
    public void Damaged_or_other_files_give_nothing(byte[] file)
    {
        var m = JpegMetadata.Read(file);

        Assert.Equal((null, null), (m.Width, m.Height));
        Assert.False(m.HasExif);
    }
}
