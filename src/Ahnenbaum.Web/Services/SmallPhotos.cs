using System.Collections.Concurrent;
using SkiaSharp;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// Small versions of the photos for the family tree and the miniatures: the originals have several MB each. Made when first needed and kept in memory while the app runs,
/// so that nothing is added to the folder of the photos and the backups. Each photo is known by the name of its file, as in <see cref="PhotoDateCache"/>.
/// </summary>
public sealed class SmallPhotos : IDisposable
{
    /// <summary>A small photo covers this area: enough for the large pictures of the hover box (288 × 360) on a screen with two pixels per point.</summary>
    private const int Width = 600;
    private const int Height = 750;
    private const int Quality = 85;

    private readonly ConcurrentDictionary<string, Lazy<Task<byte[]?>>> photos = new(StringComparer.Ordinal);
    // The tree asks for all at once, and each large photo takes up to 100 MB while it is made smaller.
    private readonly SemaphoreSlim places = new(Math.Clamp(Environment.ProcessorCount / 2, 1, 4));

    /// <summary>The small version of the photo, or null if there is none: then the original has to do. <paramref name="read"/> is only called the first time.</summary>
    public async Task<byte[]?> GetAsync(string fileName, Func<Task<byte[]?>> read)
    {
        var photo = photos.GetOrAdd(fileName, _ => new Lazy<Task<byte[]?>>(() => MakeAsync(read)));
        try
        {
            return await photo.Value;
        }
        catch
        {
            // The file could not be read, maybe only now.
            photos.TryRemove(new(fileName, photo));
            throw;
        }
    }

    public void Dispose() => places.Dispose();

    private async Task<byte[]?> MakeAsync(Func<Task<byte[]?>> read)
    {
        await places.WaitAsync();
        try
        {
            return await read() is { } jpeg ? await Task.Run(() => Make(jpeg)) : null;
        }
        finally
        {
            places.Release();
        }
    }

    /// <summary>The photo made smaller and turned as its EXIF data says; null if it is small already or cannot be read.</summary>
    public static byte[]? Make(byte[] jpeg)
    {
        try
        {
            using var data = SKData.CreateCopy(jpeg);
            using var codec = SKCodec.Create(data);
#pragma warning disable CA1508 // It is null if this is no picture, but not declared so.
            if (codec is null)
            {
                return null;
            }
#pragma warning restore CA1508

            var origin = codec.EncodedOrigin;
            var onItsSide = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
            var (width, height) = onItsSide ? (Height, Width) : (Width, Height);
            var scale = Math.Max(width / (float)codec.Info.Width, height / (float)codec.Info.Height);
            if (scale >= 1)
            {
                return null;
            }

            // A JPEG can be read at some smaller sizes directly, which is much faster.
            var size = codec.GetScaledDimensions(scale);
            using var srgb = SKColorSpace.CreateSrgb();
            using var read = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Opaque, srgb));
            if (codec.GetPixels(read.Info, read.GetPixels()) != SKCodecResult.Success)
            {
                return null;
            }

            var (w, h) = ((int)Math.Round(codec.Info.Width * scale), (int)Math.Round(codec.Info.Height * scale));
            using var small = new SKBitmap(new SKImageInfo(onItsSide ? h : w, onItsSide ? w : h, SKColorType.Rgba8888, SKAlphaType.Opaque, srgb));
            using (var canvas = new SKCanvas(small))
            using (var image = SKImage.FromBitmap(read))
            {
                canvas.SetMatrix(Turn(origin, w, h));
                canvas.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            }

            using var result = small.Encode(SKEncodedImageFormat.Jpeg, Quality);
            return result?.ToArray();
        }
        catch (Exception e) when (e is DllNotFoundException or TypeInitializationException)
        {
            // No native library for this system.
            return null;
        }
    }

    /// <summary>Turns a picture of the given size as stored to how it is shown.</summary>
    private static SKMatrix Turn(SKEncodedOrigin origin, int w, int h) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
        _ => SKMatrix.Identity,
    };
}
