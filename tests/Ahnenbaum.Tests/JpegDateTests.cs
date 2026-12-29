using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class JpegDateTests
{
    private const int Taken = 0x9003;
    private const int Digitized = 0x9004;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_when_the_photo_was_taken(bool little) =>
        Assert.Equal(new DateOnly(1985, 7, 14), JpegDate.Read(TestJpeg.WithDates(little, (Digitized, "2020:01:02 03:04:05"), (Taken, "1985:07:14 12:30:00"))));

    [Fact]
    public void Without_it_the_date_of_the_scan_counts()
    {
        Assert.Equal(new DateOnly(2020, 1, 2), JpegDate.Read(TestJpeg.WithDates(true, (Digitized, "2020:01:02 03:04:05"))));
        Assert.Equal(new DateOnly(2020, 1, 2), JpegDate.Read(TestJpeg.WithDates(true, (Taken, "0000:00:00 00:00:00"), (Digitized, "2020:01:02 03:04:05"))));
    }

    [Fact]
    public void Photos_without_a_date_have_none()
    {
        Assert.Null(JpegDate.Read([]));
        Assert.Null(JpegDate.Read([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]));
        Assert.Null(JpegDate.Read([0xFF, 0xD8, 0xFF, 0xE1, 0, 0]));
        Assert.Null(JpegDate.Read(TestJpeg.WithDates(true)));
        Assert.Null(JpegDate.Read(TestJpeg.WithDates(true, (Taken, "    :  :     :  :  "))));
    }

    [Fact]
    public void Damaged_files_do_no_harm()
    {
        var jpeg = TestJpeg.WithDates(true, (Taken, "1985:07:14 12:30:00"));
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
