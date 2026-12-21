using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>A spouse of a person, together with the marriage that links them.</summary>
public record Spouse(Marriage Marriage, Person Person);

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
        await db.Marriages.Where(m => m.Person1Id == id || m.Person2Id == id).ExecuteDeleteAsync();
        await db.People.Where(p => p.Id == id).ExecuteDeleteAsync();
    }

    public async Task<List<Marriage>> GetAllMarriagesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Marriages.AsNoTracking().OrderBy(m => m.Id).ToListAsync();
    }

    public async Task<Marriage?> FindMarriageAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Marriages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id);
    }

    public async Task<List<Spouse>> GetSpousesAsync(int personId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var marriages = await db.Marriages.AsNoTracking()
            .Where(m => m.Person1Id == personId || m.Person2Id == personId)
            .OrderBy(m => m.Id)
            .ToListAsync();
        var spouseIds = marriages.Select(m => m.SpouseOf(personId)).ToList();
        var spouses = await db.People.AsNoTracking().Where(p => spouseIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        return marriages.Select(m => new Spouse(m, spouses[m.SpouseOf(personId)])).ToList();
    }

    /// <summary>People who can be chosen as a spouse of <paramref name="personId"/> in the given marriage.</summary>
    public async Task<List<Person>> GetPossibleSpousesAsync(int personId, int marriageId = 0)
    {
        var all = await GetAllAsync();
        var married = (await GetAllMarriagesAsync())
            .Where(m => m.Id != marriageId && m.Involves(personId))
            .Select(m => m.SpouseOf(personId))
            .ToHashSet();
        return all.Where(p => p.Id != personId && !married.Contains(p.Id)).ToList();
    }

    /// <summary>Creates or updates a marriage. Returns an error message, or null on success.</summary>
    public async Task<string?> SaveMarriageAsync(Marriage marriage)
    {
        if (marriage.Person1Id == marriage.Person2Id)
            return "A person cannot marry themselves.";

        await using var db = await dbFactory.CreateDbContextAsync();
        var existing = await db.People.CountAsync(p => p.Id == marriage.Person1Id || p.Id == marriage.Person2Id);
        if (existing != 2)
            return "Please choose both spouses.";

        var duplicate = await db.Marriages.AnyAsync(m => m.Id != marriage.Id &&
            (m.Person1Id == marriage.Person1Id && m.Person2Id == marriage.Person2Id ||
             m.Person1Id == marriage.Person2Id && m.Person2Id == marriage.Person1Id));
        if (duplicate)
            return "These two people are already recorded as spouses.";

        var data = new Marriage
        {
            Id = marriage.Id,
            Person1Id = marriage.Person1Id,
            Person2Id = marriage.Person2Id,
            Date = NullIfBlank(marriage.Date),
            Place = NullIfBlank(marriage.Place),
            Divorced = marriage.Divorced,
            DivorceDate = marriage.Divorced ? NullIfBlank(marriage.DivorceDate) : null,
        };
        if (data.Id == 0)
            db.Marriages.Add(data);
        else
            db.Marriages.Update(data);

        await db.SaveChangesAsync();
        marriage.Id = data.Id;
        return null;
    }

    public async Task DeleteMarriageAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Marriages.Where(m => m.Id == id).ExecuteDeleteAsync();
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
