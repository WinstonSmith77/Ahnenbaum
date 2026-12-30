using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>The last names and places to choose from.</summary>
public partial class PersonService
{
    /// <summary>All last names, the most frequent ones (as last name or birth name) first, equally frequent ones in alphabetical order.</summary>
    public async Task<List<LastName>> GetLastNamesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var uses = (await db.People.Select(p => new { p.LastNameId, p.BirthNameId }).ToListAsync())
            // Someone with the same last and birth name counts once.
            .SelectMany(p => new[] { p.LastNameId, p.BirthNameId }.Distinct()).OfType<int>().CountBy(id => id).ToDictionary();
        // Sorted here: the database puts letters like Ä behind Z.
        return (await db.LastNames.AsNoTracking().ToListAsync())
            .OrderByDescending(n => uses.GetValueOrDefault(n.Id)).ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// Deletes the last names nobody has any more, e.g. a misspelled one after it was corrected, so that the forms do not offer them.
    /// Called last when a person was saved, as a new name is stored before the person who gets it.
    /// </summary>
    public async Task DeleteUnusedLastNamesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await DeleteUnusedLastNamesAsync(db);
    }

    private static Task<int> DeleteUnusedLastNamesAsync(FamilyTreeDbContext db) =>
        db.LastNames.Where(n => !db.People.Any(p => p.LastNameId == n.Id || p.BirthNameId == n.Id)).ExecuteDeleteAsync();

    /// <summary>All places recorded for a birth, a death or a marriage, each spelling once, the most frequent ones first, equally frequent ones in alphabetical order.</summary>
    public async Task<List<string>> GetPlacesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var places = await db.People.Select(p => p.BirthPlace)
            .Concat(db.People.Select(p => p.DeathPlace))
            .Concat(db.Marriages.Select(m => m.Place))
            .ToListAsync();
        return places.OfType<string>().Where(p => p.Length > 0).CountBy(p => p)
            .OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.CurrentCultureIgnoreCase).Select(p => p.Key).ToList();
    }

    /// <summary>Returns the id of the last name, adding it if it is new. Spelling is matched ignoring case.</summary>
    public async Task<int?> GetOrAddLastNameAsync(string? name)
    {
        name = name.NullIfBlank();
        if (name is null)
        {
            return null;
        }

        // Collapse inner whitespace, so that "van  der Berg" and "van der Berg" are the same name.
        name = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > LastName.MaxNameLength)
        {
            // The form does not take more.
            throw new ArgumentException("The last name is too long.", nameof(name));
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        // Compared here: the database ignores the case of A to Z only, but an import that of all letters.
        var names = await db.LastNames.AsNoTracking().ToListAsync();
        var existing = names.Find(n => n.Name == name) ?? names.Find(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing.Id;
        }

        var added = new LastName { Name = name };
        db.LastNames.Add(added);
        await db.SaveChangesAsync();
        return added.Id;
    }
}
