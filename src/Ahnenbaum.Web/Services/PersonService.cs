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
        return await WithNames(db.People)
            .OrderBy(p => p.LastName!.Name).ThenBy(p => p.FirstName)
            .ToListAsync();
    }

    public async Task<Person?> FindAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await WithNames(db.People).FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<List<Person>> GetChildrenAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await WithNames(db.People)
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

    /// <summary>People who can be chosen as a child of <paramref name="personId"/>: not the person or one of their ancestors.</summary>
    public async Task<List<Person>> GetPossibleChildrenAsync(int? personId)
    {
        var all = await GetAllAsync();
        if (personId is not int id)
            return all;

        var ancestors = Pedigree.Build(all.ToDictionary(p => p.Id), id).Select(a => a.Person.Id).ToHashSet();
        return all.Where(p => !ancestors.Contains(p.Id)).ToList();
    }

    /// <summary>
    /// Makes exactly the given people the children of <paramref name="personId"/>. New children get the person
    /// as father or mother, depending on <paramref name="sex"/>; children left out lose their link to the person.
    /// Returns an error message, or null on success.
    /// </summary>
    public async Task<string?> SetChildrenAsync(int personId, Sex sex, IReadOnlyCollection<int> childIds)
    {
        var all = (await GetAllAsync()).ToDictionary(p => p.Id);
        var current = all.Values.Where(p => p.FatherId == personId || p.MotherId == personId).Select(p => p.Id).ToHashSet();
        var added = childIds.Where(id => !current.Contains(id)).Distinct().ToList();
        var removed = current.Where(id => !childIds.Contains(id)).ToList();

        if (added.Count > 0 && sex == Sex.Unknown)
            return "Please set the sex to male or female before adding children.";
        if (added.Any(id => !all.ContainsKey(id)))
            return "A selected child no longer exists.";
        var ancestors = Pedigree.Build(all, personId).Select(a => a.Person.Id).ToHashSet();
        if (added.Any(ancestors.Contains))
            return "A person cannot be a child of themselves or of their descendants.";
        if (added.Any(id => (sex == Sex.Male ? all[id].FatherId : all[id].MotherId) is not null))
            return sex == Sex.Male ? "A selected child already has a father." : "A selected child already has a mother.";

        await using var db = await dbFactory.CreateDbContextAsync();
        var changed = added.Concat(removed).ToList();
        foreach (var child in await db.People.Where(p => changed.Contains(p.Id)).ToListAsync())
        {
            if (added.Contains(child.Id))
            {
                if (sex == Sex.Male) child.FatherId = personId; else child.MotherId = personId;
                continue;
            }

            if (child.FatherId == personId) child.FatherId = null;
            if (child.MotherId == personId) child.MotherId = null;
        }

        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>
    /// Makes exactly the given people the spouses of <paramref name="personId"/>: marriages to people left out are
    /// removed, new spouses get a marriage without details. Returns an error message, or null on success.
    /// </summary>
    public async Task<string?> SetSpousesAsync(int personId, IReadOnlyCollection<int> spouseIds)
    {
        if (spouseIds.Contains(personId))
            return "A person cannot marry themselves.";

        await using var db = await dbFactory.CreateDbContextAsync();
        var marriages = await db.Marriages.Where(m => m.Person1Id == personId || m.Person2Id == personId).ToListAsync();
        var current = marriages.Select(m => m.SpouseOf(personId)).ToHashSet();
        var added = spouseIds.Where(id => !current.Contains(id)).Distinct().ToList();
        if (await db.People.CountAsync(p => added.Contains(p.Id)) != added.Count)
            return "Please choose both spouses.";

        db.Marriages.RemoveRange(marriages.Where(m => !spouseIds.Contains(m.SpouseOf(personId))));
        db.Marriages.AddRange(added.Select(id => new Marriage { Person1Id = personId, Person2Id = id }));
        await db.SaveChangesAsync();
        return null;
    }

    public async Task<List<LastName>> GetLastNamesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.LastNames.AsNoTracking().OrderBy(n => n.Name).ToListAsync();
    }

    /// <summary>Returns the id of the last name, adding it if it is new. Spelling is matched ignoring case.</summary>
    public async Task<int?> GetOrAddLastNameAsync(string? name)
    {
        name = NullIfBlank(name);
        if (name is null)
            return null;

        // Collapse inner whitespace, so that "van  der Berg" and "van der Berg" are the same name.
        name = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        await using var db = await dbFactory.CreateDbContextAsync();
        var existing = await db.LastNames.FirstOrDefaultAsync(n => n.Name == name);
        if (existing is not null)
            return existing.Id;

        var added = new LastName { Name = name };
        db.LastNames.Add(added);
        await db.SaveChangesAsync();
        return added.Id;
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
        var spouses = await WithNames(db.People).Where(p => spouseIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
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
        LastNameId = p.LastNameId,
        BirthNameId = p.BirthNameId,
        Sex = p.Sex,
        BirthDate = NullIfBlank(p.BirthDate),
        BirthPlace = NullIfBlank(p.BirthPlace),
        DeathDate = NullIfBlank(p.DeathDate),
        DeathPlace = NullIfBlank(p.DeathPlace),
        Notes = NullIfBlank(p.Notes),
        FatherId = p.FatherId,
        MotherId = p.MotherId,
    };

    private static IQueryable<Person> WithNames(IQueryable<Person> people) =>
        people.AsNoTracking().Include(p => p.LastName).Include(p => p.BirthName);

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
