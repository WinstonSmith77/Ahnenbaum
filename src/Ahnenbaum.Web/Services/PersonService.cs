using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

public class PersonService(IDbContextFactory<FamilyTreeDbContext> dbFactory)
{
    public async Task<List<Person>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.People.AsNoTracking()
            .OrderBy(p => p.LastName).ThenBy(p => p.FirstName)
            .ToListAsync();
    }

    public async Task<Person?> FindAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<List<Person>> GetChildrenAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.People.AsNoTracking()
            .Where(p => p.FatherId == id || p.MotherId == id)
            .OrderBy(p => p.FirstName)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<Ancestor>> GetAncestorsAsync(int id)
    {
        var people = (await GetAllAsync()).ToDictionary(p => p.Id);
        return Pedigree.Build(people, id);
    }

    /// <summary>People who can be chosen as a parent of <paramref name="personId"/>.</summary>
    public async Task<List<Person>> GetPossibleParentsAsync(int? personId)
    {
        var all = await GetAllAsync();
        if (personId is not int id)
            return all;

        var excluded = Pedigree.Descendants(all, id);
        excluded.Add(id);
        return all.Where(p => !excluded.Contains(p.Id)).ToList();
    }

    /// <summary>Creates or updates the person. Returns an error message, or null on success.</summary>
    public async Task<string?> SaveAsync(Person person)
    {
        var error = await CheckParentsAsync(person);
        if (error is not null)
            return error;

        await using var db = await dbFactory.CreateDbContextAsync();
        var data = Copy(person);
        if (person.Id == 0)
            db.People.Add(data);
        else
            db.People.Update(data);

        await db.SaveChangesAsync();
        person.Id = data.Id;
        return null;
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        // SQLite clears the children's references via ON DELETE SET NULL,
        // but EF only does so for loaded children: so detach them first.
        await db.People.Where(p => p.FatherId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.FatherId, (int?)null));
        await db.People.Where(p => p.MotherId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.MotherId, (int?)null));
        await db.People.Where(p => p.Id == id).ExecuteDeleteAsync();
    }

    private async Task<string?> CheckParentsAsync(Person person)
    {
        if (person.FatherId is null && person.MotherId is null)
            return null;
        if (person.FatherId is not null && person.FatherId == person.MotherId)
            return "Father and mother cannot be the same person.";

        var all = await GetAllAsync();
        var ids = all.Select(p => p.Id).ToHashSet();
        if (person.FatherId is int f && !ids.Contains(f) || person.MotherId is int m && !ids.Contains(m))
            return "A selected parent no longer exists.";

        if (person.Id != 0)
        {
            var forbidden = Pedigree.Descendants(all, person.Id);
            forbidden.Add(person.Id);
            if (person.FatherId is int father && forbidden.Contains(father) || person.MotherId is int mother && forbidden.Contains(mother))
                return "A person cannot be a parent of themselves or of their descendants.";
        }

        return null;
    }

    private static Person Copy(Person p) => new()
    {
        Id = p.Id,
        FirstName = p.FirstName.Trim(),
        LastName = p.LastName.Trim(),
        BirthName = NullIfBlank(p.BirthName),
        Sex = p.Sex,
        BirthDate = NullIfBlank(p.BirthDate),
        BirthPlace = NullIfBlank(p.BirthPlace),
        DeathDate = NullIfBlank(p.DeathDate),
        DeathPlace = NullIfBlank(p.DeathPlace),
        Notes = NullIfBlank(p.Notes),
        FatherId = p.FatherId,
        MotherId = p.MotherId,
    };

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
