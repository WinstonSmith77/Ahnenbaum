using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Data;

/// <summary>
/// The names of the photo files: "Anna_Huber.jpg", "Anna_Huber_2.jpg" …, those of a couple with both names.
/// </summary>
public static class PhotoNames
{
    private const string Unknown = "Unknown";

    /// <summary>Takes two names for the same if any system does: Windows and macOS ignore the case, macOS also tells neither "ß" from "ss" nor "ü" from "u" with two dots.</summary>
    public static IEqualityComparer<string> Comparer { get; } = new FileNameComparer();

    private sealed class FileNameComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => x is null || y is null ? ReferenceEquals(x, y) : Key(x) == Key(y);

        public int GetHashCode(string obj) => Key(obj).GetHashCode(StringComparison.Ordinal);

        private static string Key(string name)
        {
            try
            {
                name = name.Normalize(NormalizationForm.FormKC);
            }
            catch (ArgumentException)
            {
                // Half a sign, in the name of a file of another program.
            }

            return name.ToUpperInvariant().Replace("ß", "SS", StringComparison.Ordinal).Replace("ẞ", "SS", StringComparison.Ordinal);
        }
    }

    /// <summary>The name of a person without index and extension. The person needs its last name loaded.</summary>
    public static string Of(Person person) =>
        $"{Part(person.MainFirstName ?? (person.FirstNames.Count > 0 ? person.FirstNames[0] : null))}_{Part(person.LastName?.Name)}";

    public static async Task<string> OfPersonAsync(FamilyTreeDbContext db, int personId) =>
        Of(await db.People.AsNoTracking().Include(p => p.LastName).FirstAsync(p => p.Id == personId));

    public static async Task<string> OfMarriageAsync(FamilyTreeDbContext db, int marriageId)
    {
        var (first, second) = await db.Marriages.AsNoTracking().Where(m => m.Id == marriageId)
            .Select(m => ValueTuple.Create(m.Person1Id, m.Person2Id)).FirstAsync();
        return $"{await OfPersonAsync(db, first)}_{await OfPersonAsync(db, second)}";
    }

    private static string Part(string? name)
    {
        // The same signs are left out on every system, as a backup can move to another one.
        var part = new string([.. (name ?? "").Where(c => !char.IsControl(c) && !"<>:\"/\\|?*".Contains(c, StringComparison.Ordinal))])
            .Trim(' ', '.').Replace(' ', '_');
        // Not within a sign of two parts, such as an emoji.
        return part.Length == 0 ? Unknown : part.Length > 50 ? part[..(char.IsHighSurrogate(part[49]) ? 49 : 50)] : part;
    }

    /// <summary>
    /// The first of "name.jpg", "name_2.jpg" … that no file in the folder has (see <see cref="Comparer"/>). A file with the same picture
    /// (<paramref name="same"/>) that no photo in <paramref name="claimed"/> has is used again.
    /// </summary>
    public static string Free(string folder, string name, Func<string, bool>? same = null, IReadOnlySet<string>? claimed = null)
    {
        var taken = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)).ToHashSet(Comparer)
            : [];
        var free = $"{name}.jpg";
        for (var i = 2; taken.Contains(free) && !(same is not null && claimed?.Contains(free) == false && same(Path.Combine(folder, free))); i++)
        {
            free = string.Create(CultureInfo.InvariantCulture, $"{name}_{i}.jpg");
        }

        return free;
    }

    public static bool Same(string file, string source) =>
        File.Exists(file) && new FileInfo(file).Length == new FileInfo(source).Length
        && File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(source));

    private static bool Fits(string? fileName, string name) =>
        Path.GetFileNameWithoutExtension(fileName) is { } own && own.StartsWith(name, StringComparison.Ordinal) && own[name.Length..] is var index
        && (index.Length == 0 || index[0] == '_' && index.Length > 1 && index[1..].All(char.IsAsciiDigit));

    /// <summary>
    /// Gives the photos that have no name yet, or one that no longer fits (the person was renamed), a file of the right name.
    /// The file is copied, as the safety copies of the database still point to the old one. Returns how many were named.
    /// </summary>
    public static async Task<int> ApplyAsync(FamilyTreeDbContext db)
    {
        if (PhotoFiles.FolderOf(db) is not { } folder)
        {
            return 0;
        }

        var named = 0;
        var claimed = (await db.Photos.Select(p => p.SavedName).Concat(db.MarriagePhotos.Select(p => p.SavedName)).ToListAsync())
            .OfType<string>().ToHashSet(Comparer);
        foreach (var photo in await db.Photos.OrderBy(p => p.PersonId).ThenBy(p => p.Position).ThenBy(p => p.Id).ToListAsync())
        {
            var name = await OfPersonAsync(db, photo.PersonId);
            if (!Fits(photo.SavedName, name) && Copy(folder, photo.FileName, name, claimed) is { } copy)
            {
                photo.SavedName = copy;
                named++;
            }
        }

        foreach (var photo in await db.MarriagePhotos.OrderBy(p => p.MarriageId).ThenBy(p => p.Position).ThenBy(p => p.Id).ToListAsync())
        {
            var name = await OfMarriageAsync(db, photo.MarriageId);
            if (!Fits(photo.SavedName, name) && Copy(folder, photo.FileName, name, claimed) is { } copy)
            {
                photo.SavedName = copy;
                named++;
            }
        }

        await db.SaveChangesAsync();
        return named;
    }

    /// <summary>The names, each with ".jpg", that the photos of the people and couples in the database can have, apart from their index.</summary>
    public static async Task<List<string>> AllAsync(FamilyTreeDbContext db)
    {
        var people = await db.People.AsNoTracking().Include(p => p.LastName).ToDictionaryAsync(p => p.Id, Of);
        var couples = await db.Marriages.AsNoTracking().Select(m => ValueTuple.Create(m.Person1Id, m.Person2Id)).ToListAsync();
        return [.. people.Values.Concat(couples.Select(c => $"{people[c.Item1]}_{people[c.Item2]}")).Select(name => $"{name}.jpg")];
    }

    private static string? Copy(string folder, string from, string name, HashSet<string> claimed)
    {
        var source = Path.Combine(folder, from);
        if (!File.Exists(source))
        {
            return null;
        }

        var free = Free(folder, name, file => Same(file, source), claimed);
        claimed.Add(free);
        var target = Path.Combine(folder, free);
        if (!File.Exists(target))
        {
            try
            {
                File.Copy(source, target + ".tmp", overwrite: true);
                File.Move(target + ".tmp", target);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Only the name is at stake: the app works with the old one, and the next start tries again.
                return null;
            }
        }

        return free;
    }
}
