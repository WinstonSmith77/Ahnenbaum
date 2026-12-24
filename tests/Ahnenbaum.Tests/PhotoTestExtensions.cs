using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

/// <summary>Shortcuts for tests that need just one photo per person.</summary>
internal static class PhotoTestExtensions
{
    /// <summary>Makes <paramref name="jpeg"/> the person's only photo, or removes all with null.</summary>
    public static Task<string?> SetPhotoAsync(this PersonService people, int personId, byte[]? jpeg) =>
        people.SetPhotosAsync(personId, jpeg is null ? [] : [new PhotoSlot(null, jpeg)]);

    /// <summary>The person's main photo, or null without one.</summary>
    public static async Task<PhotoContent?> GetMainPhotoAsync(this PersonService people, int personId) =>
        (await people.GetPhotosAsync(personId)).FirstOrDefault() is { } main ? await people.GetPhotoAsync(main.Id) : null;
}
