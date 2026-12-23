using System.Buffers.Binary;
using System.Text;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class JpegDateTests
{
    private const int Taken = 0x9003;
    private const int Digitized = 0x9004;

    /// <summary>The beginning of a JPEG file whose EXIF data has the given dates.</summary>
    internal static byte[] Jpeg(bool little, params (int Tag, string Text)[] dates)
    {
        var tiff = new List<byte>(little ? "II"u8.ToArray() : "MM"u8.ToArray());
        void Short(int value)
        {
            var b = new byte[2];
            if (little) { BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)value); } else { BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)value); }
            tiff.AddRange(b);
        }

        void Long(int value)
        {
            var b = new byte[4];
            if (little) { BinaryPrimitives.WriteInt32LittleEndian(b, value); } else { BinaryPrimitives.WriteInt32BigEndian(b, value); }
            tiff.AddRange(b);
        }

        void Entry(int tag, int type, int count, int value)
        {
            Short(tag);
            Short(type);
            Long(count);
            Long(value);
        }

        Short(42);
        Long(8);
        // The main directory at 8 points to the EXIF directory at 26, and the texts follow that one.
        Short(1);
        Entry(0x8769, 4, 1, 26);
        Long(0);
        Short(dates.Length);
        var texts = 26 + 2 + dates.Length * 12 + 4;
        for (var i = 0; i < dates.Length; i++)
        {
            Entry(dates[i].Tag, 2, 20, texts + i * 20);
        }

        Long(0);
        foreach (var (_, text) in dates)
        {
            tiff.AddRange(Encoding.ASCII.GetBytes(text.PadRight(20, '\0')));
        }

        var length = 2 + 6 + tiff.Count;
        return
        [
            0xFF, 0xD8,
            0xFF, 0xE0, 0, 4, 1, 1, // Another segment before it.
            0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. "Exif\0\0"u8, .. tiff,
            0xFF, 0xDA, 0, 2, 1, 2, 3,
        ];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_when_the_photo_was_taken(bool little) =>
        Assert.Equal(new DateOnly(1985, 7, 14), JpegDate.Read(Jpeg(little, (Digitized, "2020:01:02 03:04:05"), (Taken, "1985:07:14 12:30:00"))));

    [Fact]
    public void Without_it_the_date_of_the_scan_counts()
    {
        Assert.Equal(new DateOnly(2020, 1, 2), JpegDate.Read(Jpeg(true, (Digitized, "2020:01:02 03:04:05"))));
        Assert.Equal(new DateOnly(2020, 1, 2), JpegDate.Read(Jpeg(true, (Taken, "0000:00:00 00:00:00"), (Digitized, "2020:01:02 03:04:05"))));
    }

    [Fact]
    public void Photos_without_a_date_have_none()
    {
        Assert.Null(JpegDate.Read([]));
        Assert.Null(JpegDate.Read([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]));
        Assert.Null(JpegDate.Read([0xFF, 0xD8, 0xFF, 0xE1, 0, 0]));
        Assert.Null(JpegDate.Read(Jpeg(true)));
        Assert.Null(JpegDate.Read(Jpeg(true, (Taken, "    :  :     :  :  "))));
    }

    [Fact]
    public void Damaged_files_do_no_harm()
    {
        var jpeg = Jpeg(true, (Taken, "1985:07:14 12:30:00"));
        for (var length = 0; length < jpeg.Length; length++)
        {
            JpegDate.Read(jpeg.AsSpan(0, length));
        }

        for (var i = 0; i < jpeg.Length; i++)
        {
            var damaged = jpeg.ToArray();
            damaged[i] = 0xFF;
            JpegDate.Read(damaged);
        }
    }
}
