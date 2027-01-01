using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Web.Components;

/// <summary>
/// The photos in the person or marriage form (<see cref="PhotoInput"/>): the saved ones and newly chosen ones, in their order, the main one first.
/// Applied on Save by <see cref="SaveAsync"/> or <see cref="SaveOfMarriageAsync"/>.
/// </summary>
public sealed class PhotoChoice(IEnumerable<PhotoInfo> saved, IReadOnlyDictionary<int, PhotoDetails>? details = null)
{
    /// <summary>
    /// A photo in the list: a saved one (with its id) or a newly chosen one (with its image).
    /// <see cref="Key"/> tells them apart in the form: the id of a saved one, a negative number for a new one.
    /// <see cref="Details"/> is what the file says about itself; null if a saved file could not be read.
    /// </summary>
    public sealed record Item(int Key, int? SavedId, byte[]? Data, string Source, PhotoDetails? Details)
    {
        /// <summary>Whether to warn about the size: only for new photos, as a saved one was accepted already.</summary>
        public bool IsLarge => Data?.Length > PersonService.LargePhotoBytes;

        /// <summary>The stored date of a saved photo, null if none was entered.</summary>
        public string? StoredDate { get; init; }

        /// <summary>The date as typed, in the language of the app; empty: what the file says.</summary>
        public string Date { get; set; } = "";

        public bool DateChanged => Date != (GenealogyDate.Format(StoredDate) ?? "");

        /// <summary>The date to store. An untouched one stays as it is, also if it could not be typed like that.</summary>
        public string? NewDate => !DateChanged ? StoredDate : GenealogyDate.TryNormalize(Date, out var value) ? value : Date;

        public bool HasBadDate => DateChanged && !GenealogyDate.IsValid(Date);
    }

    /// <summary>A chosen photo without a date (EXIF), shown until the user decides whether to use it anyway.</summary>
    public sealed record Pending(byte[] Data, string Source);

    private readonly List<int> savedIds = saved.Select(p => p.Id).ToList();
    private int lastKey;

    public PhotoChoice() : this([], null)
    {
    }

    public List<Item> Items { get; } = saved.Select(p => new Item(p.Id, p.Id, null, p.Url, details?.GetValueOrDefault(p.Id))
    {
        StoredDate = p.Date,
        Date = GenealogyDate.Format(p.Date) ?? "",
    }).ToList();

    public List<Pending> Undated { get; } = [];

    /// <summary>How many choices of files are still being read: Save has to wait for them, or their photos would be lost.</summary>
    private int reading;

    /// <summary>What still keeps the photos from being saved: a UI text, or null.</summary>
    public string? Unfinished =>
        reading > 0 ? "Please wait until the photos are loaded, then save again."
        : Undated.Count > 0 ? "Please decide first whether to use the photos without a date."
        : Items.Any(i => i.HasBadDate) ? "Please check the date of the photo. Write it like 12 Mar 1987, Mar 1987, 1987, about 1987, before 1987 or between 1980 and 1990."
        : null;

    /// <summary>Call this before reading chosen files, and <see cref="StopReading"/> afterwards, whatever became of them.</summary>
    public void StartReading() => reading++;

    public bool IsReading => reading > 0;

    public void StopReading() => reading--;

    /// <summary>Why the last chosen file was refused: a UI text, or null.</summary>
    public string? Error { get; set; }

    /// <summary>For telling whether the form was changed.</summary>
    public string State => string.Join(",", Items.Select(i => $"{i.Key}:{i.Date}")) + $";{Undated.Count};{reading}";

    private bool Changed => !Items.Select(i => i.Key).SequenceEqual(savedIds) || Items.Any(i => i.DateChanged);

    public void Add(byte[] jpeg) => Items.Add(new Item(--lastKey, null, jpeg, DataUrl(jpeg), PhotoDetails.Of(jpeg)));

    public void Hold(byte[] undated) => Undated.Add(new Pending(undated, DataUrl(undated)));

    public void UseUndated(Pending pending)
    {
        if (Undated.Remove(pending))
        {
            Items.Add(new Item(--lastKey, null, pending.Data, pending.Source, PhotoDetails.Of(pending.Data)));
        }
    }

    public void DropUndated(Pending pending) => Undated.Remove(pending);

    public void Remove(Item item)
    {
        Items.Remove(item);
        Error = null;
    }

    /// <summary>Moves the photo to the front, where the main photo is.</summary>
    public void MakeMain(Item item)
    {
        if (Items.Remove(item))
        {
            Items.Insert(0, item);
        }
    }

    /// <summary>Moves the photo one place to the front (-1) or the back (+1).</summary>
    public void Move(Item item, int by)
    {
        var from = Items.IndexOf(item);
        var to = from + by;
        if (from >= 0 && to >= 0 && to < Items.Count)
        {
            (Items[from], Items[to]) = (Items[to], Items[from]);
        }
    }

    /// <summary>Stores the photos for the person, if they were changed. Returns an error message, or null.</summary>
    public async Task<string?> SaveAsync(PersonService people, int id) =>
        Changed ? await people.SetPhotosAsync(id, Slots) : null;

    /// <summary>Like <see cref="SaveAsync"/>, for a marriage.</summary>
    public async Task<string?> SaveOfMarriageAsync(PersonService people, int id) =>
        Changed ? await people.SetMarriagePhotosAsync(id, Slots) : null;

    private List<PhotoSlot> Slots => Items.Select(i => new PhotoSlot(i.SavedId, i.Data, i.NewDate)).ToList();

    private static string DataUrl(byte[] jpeg) => $"data:image/jpeg;base64,{Convert.ToBase64String(jpeg)}";
}
