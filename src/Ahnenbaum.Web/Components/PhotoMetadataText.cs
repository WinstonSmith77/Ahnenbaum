using System.Globalization;
using Ahnenbaum.Web.Services;
using Microsoft.Extensions.Localization;

namespace Ahnenbaum.Web.Components;

/// <summary>
/// The hover text of a photo in the person form: what its file says about itself, one line each — when it was taken or scanned,
/// the camera, the software, where it was taken, and its size in pixels and bytes.
/// </summary>
public static class PhotoMetadataText
{
    public static string Build(PhotoDetails details, IStringLocalizer L)
    {
        var m = details.Metadata;
        var lines = new List<string>();
        if (m.Taken is { } taken)
        {
            lines.Add(L["Taken {0}", PersonHoverText.Day(taken) + (m.TakenTime is { } time ? ", " + time.ToString("HH:mm", CultureInfo.InvariantCulture) : "")]);
        }
        else if (m.Scanned is { } scanned)
        {
            lines.Add(L["Scanned {0}", PersonHoverText.Day(scanned)]);
        }

        if (m.Camera is { } camera)
        {
            lines.Add(camera);
        }

        if (m.Software is { } software)
        {
            lines.Add(L["Software: {0}", software]);
        }

        if (m.Latitude is { } latitude && m.Longitude is { } longitude)
        {
            lines.Add(L["Taken at {0}", string.Create(CultureInfo.InvariantCulture, $"{latitude:0.00000}, {longitude:0.00000}")]);
        }

        lines.Add(Size(details, L));
        if (!m.HasExif)
        {
            lines.Add(L["No camera data"]);
        }

        return string.Join('\n', lines);
    }

    /// <summary>E.g. "2.1 MB" or "340 KB", in the format of the language.</summary>
    public static string Bytes(long bytes, IStringLocalizer L) => bytes >= 1024 * 1024
        ? L["{0} MB", (bytes / 1024.0 / 1024).ToString("0.0", CultureInfo.CurrentCulture)]
        : L["{0} KB", Math.Max(1, bytes / 1024).ToString("N0", CultureInfo.CurrentCulture)];

    /// <summary>E.g. "3000 × 2000 px · 2.1 MB"; the numbers in the format of the language.</summary>
    private static string Size(PhotoDetails details, IStringLocalizer L)
    {
        var m = details.Metadata;
        var bytes = Bytes(details.Bytes, L);
        return m.Width is { } width && m.Height is { } height
            ? $"{L["{0} × {1} px", width.ToString("N0", CultureInfo.CurrentCulture), height.ToString("N0", CultureInfo.CurrentCulture)]} · {bytes}"
            : bytes;
    }
}
