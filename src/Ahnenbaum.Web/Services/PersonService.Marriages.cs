using System.Text.Json;
using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>A spouse of a person, together with the marriage that links them.</summary>
public record Spouse(Marriage Marriage, Person Person);

/// <summary>The marriages.</summary>
public partial class PersonService
{
    /// <summary>Like <see cref="GetPersonStateAsync"/>, for the marriage form: the marriage and its photos.</summary>
    public async Task<string?> GetMarriageStateAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Marriages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id) is not { } marriage ? null : JsonSerializer.Serialize(new
        {
            marriage,
            Photos = await db.MarriagePhotos.Where(p => p.MarriageId == id).OrderBy(p => p.Id).Select(p => new { p.Id, p.Position }).ToListAsync(),
        });
    }

    /// <summary>
    /// Makes exactly the given people the spouses of <paramref name="personId"/>: marriages to people left out are
    /// removed, new spouses get a marriage without details. Returns an error message, or null on success.
    /// </summary>
    public async Task<string?> SetSpousesAsync(int personId, IReadOnlyCollection<int> spouseIds)
    {
        if (spouseIds.Contains(personId))
        {
            return "A person cannot marry themselves.";
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var marriages = await db.Marriages.Where(m => m.Person1Id == personId || m.Person2Id == personId).ToListAsync();
        var current = marriages.Select(m => m.SpouseOf(personId)).ToHashSet();
        var added = spouseIds.Where(id => !current.Contains(id)).Distinct().ToList();
        if (await db.People.CountAsync(p => added.Contains(p.Id)) != added.Count)
        {
            return "Please choose both spouses.";
        }

        db.Marriages.RemoveRange(marriages.Where(m => !spouseIds.Contains(m.SpouseOf(personId))));
        db.Marriages.AddRange(added.Select(id => new Marriage { Person1Id = personId, Person2Id = id }));
        await db.SaveChangesAsync();
        return null;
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
        await using var db = await dbFactory.CreateDbContextAsync();
        var married = (await db.Marriages.AsNoTracking()
                .Where(m => m.Id != marriageId && (m.Person1Id == personId || m.Person2Id == personId))
                .ToListAsync())
            .Select(m => m.SpouseOf(personId))
            .ToHashSet();
        return all.Where(p => p.Id != personId && !married.Contains(p.Id)).ToList();
    }

    /// <summary>Creates or updates a marriage. Returns an error message, or null on success.</summary>
    public async Task<string?> SaveMarriageAsync(Marriage marriage)
    {
        if (marriage.Person1Id == marriage.Person2Id)
        {
            return "A person cannot marry themselves.";
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var existing = await db.People.CountAsync(p => p.Id == marriage.Person1Id || p.Id == marriage.Person2Id);
        if (existing != 2)
        {
            return "Please choose both spouses.";
        }

        var duplicate = await db.Marriages.AnyAsync(m => m.Id != marriage.Id &&
            (m.Person1Id == marriage.Person1Id && m.Person2Id == marriage.Person2Id ||
             m.Person1Id == marriage.Person2Id && m.Person2Id == marriage.Person1Id));
        if (duplicate)
        {
            return "These two people are already recorded as spouses.";
        }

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
        var stored = data.Id == 0 ? null : await db.Marriages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == data.Id);
        if (data.Id != 0 && stored is null)
        {
            // Removed in another tab.
            return "This marriage or person does not exist.";
        }

        if (!CheckDate(data.Date, stored?.Date, out var date))
        {
            return "Please check the date of marriage. Write it like 12 Mar 1850, Mar 1850, 1850, about 1850, before 1850 or between 1850 and 1860.";
        }

        if (!CheckDate(data.DivorceDate, stored?.DivorceDate, out var divorce))
        {
            return "Please check the date of divorce. Write it like 12 Mar 1850, Mar 1850, 1850, about 1850, before 1850 or between 1850 and 1860.";
        }

        data.Date = date;
        data.DivorceDate = divorce;

        if (data.Id == 0)
        {
            db.Marriages.Add(data);
        }
        else
        {
            db.Marriages.Update(data);
        }

        await db.SaveChangesAsync();
        marriage.Id = data.Id;
        return null;
    }

    public async Task DeleteMarriageAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Marriages.Where(m => m.Id == id).ExecuteDeleteAsync();
    }
}
