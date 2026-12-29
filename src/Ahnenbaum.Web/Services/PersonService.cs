using System.Text.Json;
using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>A date that could not be read; <see cref="Field"/> is the UI text naming it.</summary>
public record UnclearDate(string Who, string Field, string Value, string EditUrl);

/// <summary>Reads and writes the people. The parts for photos, marriages, and last names and places are in files of their own.</summary>
public partial class PersonService(IDbContextFactory<FamilyTreeDbContext> dbFactory, PhotoDateCache? photoDates = null)
{
    /// <summary>Whether anyone is recorded yet.</summary>
    public async Task<bool> AnyAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.People.AnyAsync();
    }

    /// <summary>How many people are recorded.</summary>
    public async Task<int> CountAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.People.CountAsync();
    }

    public async Task<List<Person>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        // Sorted here: in the database the first names are a JSON array.
        return (await WithNames(db.People).ToListAsync())
            .OrderBy(p => p.LastName?.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<Person?> FindAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await WithNames(db.People).FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<List<Person>> GetChildrenAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return (await WithNames(db.People).Where(p => p.FatherId == id || p.MotherId == id).ToListAsync())
            .OrderBy(p => p.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<Ancestor>> GetAncestorsAsync(int id)
    {
        var people = (await GetAllAsync()).ToDictionary(p => p.Id);
        return Pedigree.Build(people, id);
    }

    /// <summary>People who can be chosen as a parent of <paramref name="personId"/>.</summary>
    public async Task<List<Person>> GetPossibleParentsAsync(int? personId) => PossibleParents(await GetAllAsync(), personId);

    /// <summary>Those of <paramref name="all"/> who can be chosen as a parent of <paramref name="personId"/>.</summary>
    public static List<Person> PossibleParents(List<Person> all, int? personId)
    {
        if (personId is not int id)
        {
            return all;
        }

        var excluded = Pedigree.Descendants(all, id);
        excluded.Add(id);
        return all.Where(p => !excluded.Contains(p.Id)).ToList();
    }

    /// <summary>Creates or updates the person. Returns an error message, or null on success.</summary>
    public async Task<string?> SaveAsync(Person person)
    {
        var error = await CheckParentsAsync(person);
        if (error is not null)
        {
            return error;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var data = Copy(person);
        var stored = person.Id == 0 ? null : await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == person.Id);
        if (person.Id != 0 && stored is null)
        {
            // Deleted in another tab.
            return "This person does not exist.";
        }

        // A name chosen in the form can be gone by now, as unused ones are deleted.
        int[] names = [.. new[] { data.LastNameId, data.BirthNameId }.OfType<int>().Distinct()];
        if (await db.LastNames.CountAsync(n => names.Contains(n.Id)) != names.Length)
        {
            return Outdated;
        }

        if (data.FirstName.Length > 200)
        {
            return "The first names are too long (at most 200 characters).";
        }

        if (!CheckDate(data.BirthDate, stored?.BirthDate, out var birth))
        {
            return "Please check the date of birth. Write it like 12 Mar 1850, Mar 1850, 1850, about 1850, before 1850 or between 1850 and 1860.";
        }

        if (!CheckDate(data.DeathDate, stored?.DeathDate, out var death))
        {
            return "Please check the date of death. Write it like 12 Mar 1850, Mar 1850, 1850, about 1850, before 1850 or between 1850 and 1860.";
        }

        data.BirthDate = birth;
        data.DeathDate = death;

        if (person.Id == 0)
        {
            db.People.Add(data);
        }
        else
        {
            db.People.Update(data);
        }

        await db.SaveChangesAsync();
        person.Id = data.Id;
        return null;
    }

    /// <summary>The error message when what a form shows is no longer what is stored.</summary>
    public const string Outdated = "The data was changed in another window or tab since you opened this form. Please open the form again and repeat your changes.";

    /// <summary>
    /// Everything stored that the person form writes: the person with their photos, marriages (with photos), children and nicknames, as one text.
    /// A form compares it with the one from when it was opened, so that saving never overwrites newer data with what it showed then.
    /// Null if there is no such person.
    /// </summary>
    public async Task<string?> GetPersonStateAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) is not { } person)
        {
            return null;
        }

        var marriages = await db.Marriages.AsNoTracking().Where(m => m.Person1Id == id || m.Person2Id == id).OrderBy(m => m.Id).ToListAsync();
        return JsonSerializer.Serialize(new
        {
            person,
            Photos = await db.Photos.Where(p => p.PersonId == id).OrderBy(p => p.Id).Select(p => new { p.Id, p.Position }).ToListAsync(),
            Marriages = marriages,
            MarriagePhotos = await db.MarriagePhotos.Where(p => p.Marriage!.Person1Id == id || p.Marriage.Person2Id == id)
                .OrderBy(p => p.Id).Select(p => new { p.Id, p.MarriageId, p.Position }).ToListAsync(),
            Children = await db.People.Where(p => p.FatherId == id || p.MotherId == id).OrderBy(p => p.Id).Select(p => new { p.Id, p.FatherId, p.MotherId }).ToListAsync(),
            Nicknames = await db.Nicknames.Where(n => n.PersonId == id).OrderBy(n => n.Id).Select(n => new { n.GroupId, n.Name }).ToListAsync(),
        });
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        // All or nothing: each statement would otherwise be saved on its own.
        await using var transaction = await db.Database.BeginTransactionAsync();
        // SQLite clears the children's references via ON DELETE SET NULL,
        // but EF only does so for loaded children: so detach them first.
        await db.People.Where(p => p.FatherId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.FatherId, (int?)null));
        await db.People.Where(p => p.MotherId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.MotherId, (int?)null));
        await db.Marriages.Where(m => m.Person1Id == id || m.Person2Id == id).ExecuteDeleteAsync();
        await db.Photos.Where(p => p.PersonId == id).ExecuteDeleteAsync();
        await db.GroupMembers.Where(m => m.PersonId == id).ExecuteDeleteAsync();
        await db.Nicknames.Where(n => n.PersonId == id).ExecuteDeleteAsync();
        await db.People.Where(p => p.Id == id).ExecuteDeleteAsync();
        await DeleteUnusedLastNamesAsync(db);
        await transaction.CommitAsync();
    }

    /// <summary>Those of <paramref name="all"/> who can be chosen as a child of <paramref name="personId"/>: not the person or one of their ancestors.</summary>
    public static List<Person> PossibleChildren(List<Person> all, int? personId)
    {
        if (personId is not int id)
        {
            return all;
        }

        var ancestors = Pedigree.Build(all.ToDictionary(p => p.Id), id).Select(a => a.Person.Id).ToHashSet();
        return all.Where(p => !ancestors.Contains(p.Id)).ToList();
    }

    /// <summary>
    /// Makes exactly the given people the children of <paramref name="personId"/>. New children get the person
    /// as father or mother, depending on <paramref name="sex"/>, and so do those who had them as the other one
    /// before the sex was changed; children left out lose their link to the person.
    /// Returns an error message, or null on success.
    /// </summary>
    public async Task<string?> SetChildrenAsync(int personId, Sex sex, IReadOnlyCollection<int> childIds)
    {
        var all = (await GetAllAsync()).ToDictionary(p => p.Id);
        var current = all.Values.Where(p => p.FatherId == personId || p.MotherId == personId).Select(p => p.Id).ToHashSet();
        var added = childIds.Where(id => !current.Contains(id)).Distinct().ToList();
        var removed = current.Where(id => !childIds.Contains(id)).ToList();
        // Linked as father, but the person is a woman now, or the other way round.
        var moved = sex == Sex.Unknown ? []
            : current.Where(id => childIds.Contains(id) && (sex == Sex.Male ? all[id].MotherId : all[id].FatherId) == personId).ToList();

        if (added.Count > 0 && sex == Sex.Unknown)
        {
            return "Please set the sex to male or female before adding children.";
        }

        if (added.Any(id => !all.ContainsKey(id)))
        {
            return "A selected child no longer exists.";
        }

        var ancestors = Pedigree.Build(all, personId).Select(a => a.Person.Id).ToHashSet();
        if (added.Any(ancestors.Contains))
        {
            return "A person cannot be a child of themselves or of their descendants.";
        }

        if (added.Concat(moved).Any(id => (sex == Sex.Male ? all[id].FatherId : all[id].MotherId) is not null))
        {
            return sex == Sex.Male ? "A selected child already has a father." : "A selected child already has a mother.";
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var changed = added.Concat(moved).Concat(removed).ToList();
        foreach (var child in await db.People.Where(p => changed.Contains(p.Id)).ToListAsync())
        {
            if (child.FatherId == personId)
            {
                child.FatherId = null;
            }

            if (child.MotherId == personId)
            {
                child.MotherId = null;
            }

            if (removed.Contains(child.Id))
            {
                continue;
            }

            if (sex == Sex.Male)
            {
                child.FatherId = personId;
            }
            else
            {
                child.MotherId = personId;
            }
        }

        await db.SaveChangesAsync();
        return null;
    }

    private async Task<string?> CheckParentsAsync(Person person)
    {
        if (person.FatherId is null && person.MotherId is null)
        {
            return null;
        }

        if (person.FatherId is not null && person.FatherId == person.MotherId)
        {
            return "Father and mother cannot be the same person.";
        }

        var all = await GetAllAsync();
        var ids = all.Select(p => p.Id).ToHashSet();
        if (person.FatherId is int f && !ids.Contains(f) || person.MotherId is int m && !ids.Contains(m))
        {
            return "A selected parent no longer exists.";
        }

        // Only new links: an old one that does not fit stays until someone corrects it, listed on the start page.
        var stored = all.Find(p => p.Id == person.Id);
        if (person.FatherId != stored?.FatherId && all.Find(p => p.Id == person.FatherId)?.Sex == Sex.Female)
        {
            return "A woman cannot be the father.";
        }

        if (person.MotherId != stored?.MotherId && all.Find(p => p.Id == person.MotherId)?.Sex == Sex.Male)
        {
            return "A man cannot be the mother.";
        }

        if (person.Id != 0)
        {
            var forbidden = Pedigree.Descendants(all, person.Id);
            forbidden.Add(person.Id);
            if (person.FatherId is int father && forbidden.Contains(father) || person.MotherId is int mother && forbidden.Contains(mother))
            {
                return "A person cannot be a parent of themselves or of their descendants.";
            }
        }

        return null;
    }

    /// <summary>
    /// Converts a typed date to the stored form. An unclear date is refused, unless it is the unchanged old
    /// value: dates from before the format was enforced stay until someone corrects them.
    /// </summary>
    private static bool CheckDate(string? text, string? stored, out string? value)
    {
        if (GenealogyDate.TryNormalize(text, out value))
        {
            return true;
        }

        return value == stored;
    }

    /// <summary>
    /// Dates that are not clearly readable, mostly entered before the date format was enforced.
    /// <paramref name="people"/>: everyone, if already loaded (with their names).
    /// </summary>
    public async Task<List<UnclearDate>> GetUnclearDatesAsync(IReadOnlyCollection<Person>? people = null)
    {
        var result = new List<UnclearDate>();
        people ??= await GetAllAsync();
        foreach (var p in people)
        {
            if (!GenealogyDate.IsValid(p.BirthDate))
            {
                result.Add(new(p.FullName, "Date of birth", p.BirthDate!, $"person/{p.Id}/edit"));
            }

            if (!GenealogyDate.IsValid(p.DeathDate))
            {
                result.Add(new(p.FullName, "Date of death", p.DeathDate!, $"person/{p.Id}/edit"));
            }
        }

        var names = people.ToDictionary(p => p.Id, p => p.FullName);
        foreach (var m in await GetAllMarriagesAsync())
        {
            var couple = $"{names.GetValueOrDefault(m.Person1Id)} & {names.GetValueOrDefault(m.Person2Id)}";
            if (!GenealogyDate.IsValid(m.Date))
            {
                result.Add(new(couple, "Date of marriage", m.Date!, $"marriage/{m.Id}/edit?personId={m.Person1Id}"));
            }

            if (!GenealogyDate.IsValid(m.DivorceDate))
            {
                result.Add(new(couple, "Date of divorce", m.DivorceDate!, $"marriage/{m.Id}/edit?personId={m.Person1Id}"));
            }
        }

        return result;
    }

    private static Person Copy(Person p)
    {
        var firstNames = Person.CleanFirstNames(p.FirstNames);
        return new()
        {
            Id = p.Id,
            FirstNames = firstNames,
            MainFirstName = Person.CleanMainFirstName(firstNames, p.MainFirstName),
            FirstNameCertainties = Person.CleanFirstNameCertainties(p.FirstNames, p.FirstNameCertainties),
            Certainty = p.CleanCertainty(),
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
    }

    private static IQueryable<Person> WithNames(IQueryable<Person> people) =>
        people.AsNoTracking().Include(p => p.LastName).Include(p => p.BirthName);

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
