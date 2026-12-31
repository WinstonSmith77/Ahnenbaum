using Ahnenbaum.Web.Services;
using SkiaSharp;

namespace Ahnenbaum.Tests;

public sealed class SmallPhotosTests : IDisposable
{
    private readonly SmallPhotos photos = new();

    public void Dispose() => photos.Dispose();

    /// <summary>A photo with a red left and a blue right half, and an EXIF orientation if it is not 1.</summary>
    private static byte[] Jpeg(int width, int height, ushort orientation = 1)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        using (var red = new SKPaint { Color = SKColors.Red })
        {
            canvas.Clear(SKColors.Blue);
            canvas.DrawRect(0, 0, width / 2f, height, red);
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        var jpeg = data.ToArray();
        byte[] exif = [0xFF, 0xE1, 0, 34, .. "Exif\0\0"u8, .. "MM"u8, 0, 42, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, 0, 0, 0, 0];
        return orientation == 1 ? jpeg : [.. jpeg[..2], .. exif, .. jpeg[2..]];
    }

    [Theory]
    [InlineData(4000, 3000, 1000, 750)]
    [InlineData(3000, 4000, 600, 800)]
    [InlineData(1000, 5000, 600, 3000)]
    public void Covers_the_area_and_keeps_the_proportions(int width, int height, int smallWidth, int smallHeight)
    {
        var original = Jpeg(width, height);
        var small = SmallPhotos.Make(original)!;

        using var bitmap = SKBitmap.Decode(small);
        Assert.Equal((smallWidth, smallHeight), (bitmap.Width, bitmap.Height));
        Assert.True(PersonService.IsJpeg(small) && small.Length < original.Length);
    }

    // Where the red half, on the left in the file, is shown.
    [Theory]
    [InlineData(1, 0, .5)]
    [InlineData(2, 1, .5)]
    [InlineData(3, 1, .5)]
    [InlineData(4, 0, .5)]
    [InlineData(5, .5, 0)]
    [InlineData(6, .5, 0)]
    [InlineData(7, .5, 1)]
    [InlineData(8, .5, 1)]
    public void Turns_the_photo_as_its_camera_said(ushort orientation, double redX, double redY)
    {
        using var bitmap = SKBitmap.Decode(SmallPhotos.Make(Jpeg(3000, 2000, orientation)));

        Assert.Equal(orientation >= 5, bitmap.Height > bitmap.Width);
        SKColor At(double x, double y) => bitmap.GetPixel((int)(10 + x * (bitmap.Width - 21)), (int)(10 + y * (bitmap.Height - 21)));
        Assert.True(At(redX, redY) is { Red: > 200, Blue: < 50 });
        Assert.True(At(1 - redX, 1 - redY) is { Red: < 50, Blue: > 200 });
    }

    [Fact]
    public void Leaves_small_and_unreadable_photos_alone()
    {
        Assert.Null(SmallPhotos.Make(Jpeg(300, 400)));
        Assert.Null(SmallPhotos.Make(TestJpeg.Small));
        Assert.Null(SmallPhotos.Make([]));
        // Only half of the file.
        var jpeg = Jpeg(3000, 2000);
        Assert.Null(SmallPhotos.Make(jpeg[..(jpeg.Length / 2)]));
    }

    [Fact]
    public async Task Reads_each_photo_only_once_but_tries_again_after_a_failure()
    {
        var reads = 0;
        Task<byte[]?> Read()
        {
            reads++;
            return reads == 1 ? Task.FromException<byte[]?>(new IOException("In use.")) : Task.FromResult<byte[]?>(Jpeg(2000, 2000));
        }

        await Assert.ThrowsAsync<IOException>(() => photos.GetAsync("1-1.jpg", Read));
        var all = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => photos.GetAsync("1-1.jpg", Read)));

        Assert.Equal(2, reads);
        Assert.All(all, small => Assert.Same(all[0], small));
        Assert.NotNull(all[0]);
    }
}
