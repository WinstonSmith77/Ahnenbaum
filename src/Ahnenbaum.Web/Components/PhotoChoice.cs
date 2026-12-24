using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Web.Components;

/// <summary>
/// The photo in the person form (<see cref="PhotoInput"/>): the saved one (by when it was saved), a newly chosen one, or removed.
/// Applied on Save by <see cref="SaveAsync"/>.
/// </summary>
public sealed class PhotoChoice(int? personId, DateTime? savedAt)
{
    /// <summary>A newly chosen photo, to be saved.</summary>
    public byte[]? New { get; private set; }

    /// <summary>Whether the saved photo is to be removed.</summary>
    public bool Removed { get; private set; }

    /// <summary>A chosen photo without a date (EXIF), shown until the user decides whether to use it anyway.</summary>
    public byte[]? Undated { get; private set; }

    /// <summary>Why the last chosen file was refused: a UI text, or null.</summary>
    public string? Error { get; set; }

    private string? newSource;
    private string? undatedSource;

    /// <summary>What the preview shows, or null for no photo.</summary>
    public string? Source =>
        undatedSource ?? newSource ?? (!Removed && savedAt is DateTime date ? $"photos/{personId}?v={date.Ticks}" : null);

    /// <summary>For telling whether the form was changed.</summary>
    public string State => $"{New is not null},{Removed},{Undated is not null}";

    public void Use(byte[] jpeg)
    {
        DropUndated();
        New = jpeg;
        newSource = DataUrl(jpeg);
        Removed = false;
    }

    public void Hold(byte[] undated)
    {
        Undated = undated;
        undatedSource = DataUrl(undated);
    }

    public void UseUndated()
    {
        if (Undated is { } jpeg)
        {
            Use(jpeg);
        }
    }

    public void DropUndated()
    {
        Undated = null;
        undatedSource = null;
    }

    public void Remove()
    {
        DropUndated();
        New = null;
        newSource = null;
        Removed = true;
        Error = null;
    }

    /// <summary>Stores the choice for the person. Returns an error message, or null.</summary>
    public async Task<string?> SaveAsync(PersonService people, int id) =>
        New is not null || Removed ? await people.SetPhotoAsync(id, New) : null;

    private static string DataUrl(byte[] jpeg) => $"data:image/jpeg;base64,{Convert.ToBase64String(jpeg)}";
}
