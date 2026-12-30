using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public sealed class JpegMetadataTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_size_dates_camera_software_and_place(bool little)
    {
        var jpeg = TestJpeg.Create(little, (3000, 2000),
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
        var m = JpegMetadata.Read(TestJpeg.Create(true, null, new() { [0x010F] = "NIKON CORPORATION", [0x0110] = "D90" }));
        Assert.Equal("NIKON CORPORATION D90", m.Camera);

        Assert.Equal("NIKON D90", JpegMetadata.Read(TestJpeg.Create(true, null, new() { [0x010F] = "NIKON CORPORATION", [0x0110] = "NIKON D90" })).Camera);
        Assert.Equal("Fuji", JpegMetadata.Read(TestJpeg.Create(true, null, new() { [0x010F] = "Fuji" })).Camera);
    }

    [Fact]
    public void A_text_ends_at_the_first_zero_byte()
    {
        var m = JpegMetadata.Read(TestJpeg.Create(true, null, new() { [0x010F] = "Canon\0\0rest", [0x0110] = "\0EOS", [0x0131] = "GIMP \0\u0001" }));
        Assert.Equal(("Canon", "GIMP"), (m.Camera, m.Software));
    }

    [Fact]
    public void Swaps_width_and_height_of_a_picture_turned_by_a_quarter()
    {
        var turned = JpegMetadata.Read(TestJpeg.Create(false, (4000, 3000), new() { [0x0112] = (ushort)6 }));
        var upright = JpegMetadata.Read(TestJpeg.Create(false, (4000, 3000), new() { [0x0112] = (ushort)1 }));

        Assert.Equal((3000, 4000), (turned.Width, turned.Height));
        Assert.Equal((4000, 3000), (upright.Width, upright.Height));
    }

    [Fact]
    public void A_scan_has_only_a_date_and_a_date_without_time_is_kept()
    {
        var scan = JpegMetadata.Read(TestJpeg.Create(true, null, [], new() { [0x9004] = "2001:03:03 10:00:00" }));
        Assert.Equal((null, new DateOnly(2001, 3, 3)), (scan.Taken, scan.Scanned));

        var noTime = JpegMetadata.Read(TestJpeg.Create(true, null, [], new() { [0x9003] = "1985:07:14" }));
        Assert.Equal((new DateOnly(1985, 7, 14), null), (noTime.Taken, noTime.TakenTime));
    }

    [Fact]
    public void Skips_the_padding_allowed_between_segments()
    {
        var jpeg = TestJpeg.Create(true, (300, 200), new() { [0x0110] = "D90" });
        byte[] padded = [.. jpeg[..2], 0xFF, 0xFF, .. jpeg[2..]];

        var m = JpegMetadata.Read(padded);
        Assert.Equal((300, 200, "D90"), (m.Width, m.Height, m.Camera));
        Assert.Null(JpegMetadata.Read([0xFF, 0xD8, 0xFF, 0xFF, 0xFF, 0xFF]).Width);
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
        var m = JpegMetadata.Read(TestJpeg.Create(true, null, [], gps: new() { [1] = "N", [2] = new[] { 52.0, 31.0, 12.0 } }));

        Assert.Null(m.Latitude);
        Assert.Null(m.Longitude);
    }

    [Theory]
    [InlineData(90, 180, true)]
    [InlineData(91, 0, false)]
    [InlineData(0, 181, false)]
    public void A_place_has_to_be_on_the_earth(double latitude, double longitude, bool expected)
    {
        var m = JpegMetadata.Read(TestJpeg.Create(true, null, [],
            gps: new() { [1] = "N", [2] = new[] { latitude, 0, 0 }, [3] = "E", [4] = new[] { longitude, 0, 0 } }));

        Assert.Equal(expected, m.Latitude is not null);
        Assert.Equal(expected, m.Longitude is not null);
    }

    [Fact]
    public void Empty_coordinates_are_no_place()
    {
        double[] empty = [double.NaN, double.NaN, double.NaN];
        var m = JpegMetadata.Read(TestJpeg.Create(true, null, [], gps: new() { [1] = "N", [2] = empty, [3] = "E", [4] = empty }));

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
