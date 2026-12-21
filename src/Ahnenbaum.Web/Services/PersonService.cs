using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

public class PersonService(IDbContextFactory<AhnenbaumDbContext> dbFactory)
{
    public async Task<List<Person>> AlleAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Personen.AsNoTracking()
            .OrderBy(p => p.Nachname).ThenBy(p => p.Vorname)
            .ToListAsync();
    }

    public async Task<Person?> FindeAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Personen.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<List<Person>> KinderAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Personen.AsNoTracking()
            .Where(p => p.VaterId == id || p.MutterId == id)
            .OrderBy(p => p.Vorname)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<Ahn>> AhnenAsync(int id)
    {
        var personen = (await AlleAsync()).ToDictionary(p => p.Id);
        return Ahnentafel.Erstelle(personen, id);
    }

    /// <summary>Personen, die als Elternteil von <paramref name="personId"/> in Frage kommen.</summary>
    public async Task<List<Person>> MoeglicheElternAsync(int? personId)
    {
        var alle = await AlleAsync();
        if (personId is not int id)
            return alle;

        var ausgeschlossen = Ahnentafel.Nachkommen(alle, id);
        ausgeschlossen.Add(id);
        return alle.Where(p => !ausgeschlossen.Contains(p.Id)).ToList();
    }

    /// <summary>Legt die Person an oder ändert sie. Liefert eine Fehlermeldung oder null.</summary>
    public async Task<string?> SpeichernAsync(Person person)
    {
        var fehler = await PruefeElternAsync(person);
        if (fehler is not null)
            return fehler;

        await using var db = await dbFactory.CreateDbContextAsync();
        var daten = Kopie(person);
        if (person.Id == 0)
            db.Personen.Add(daten);
        else
            db.Personen.Update(daten);

        await db.SaveChangesAsync();
        person.Id = daten.Id;
        return null;
    }

    public async Task LoeschenAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        // SQLite setzt die Verweise der Kinder per ON DELETE SET NULL zurück,
        // EF tut das aber nur für geladene Kinder: deshalb erst diese lösen.
        await db.Personen.Where(p => p.VaterId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.VaterId, (int?)null));
        await db.Personen.Where(p => p.MutterId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.MutterId, (int?)null));
        await db.Personen.Where(p => p.Id == id).ExecuteDeleteAsync();
    }

    private async Task<string?> PruefeElternAsync(Person person)
    {
        if (person.VaterId is null && person.MutterId is null)
            return null;
        if (person.VaterId is not null && person.VaterId == person.MutterId)
            return "Vater und Mutter können nicht dieselbe Person sein.";

        var alle = await AlleAsync();
        var ids = alle.Select(p => p.Id).ToHashSet();
        if (person.VaterId is int v && !ids.Contains(v) || person.MutterId is int m && !ids.Contains(m))
            return "Ein gewählter Elternteil existiert nicht mehr.";

        if (person.Id != 0)
        {
            var verboten = Ahnentafel.Nachkommen(alle, person.Id);
            verboten.Add(person.Id);
            if (person.VaterId is int vater && verboten.Contains(vater) || person.MutterId is int mutter && verboten.Contains(mutter))
                return "Eine Person kann nicht Elternteil von sich selbst oder ihren Nachkommen sein.";
        }

        return null;
    }

    private static Person Kopie(Person p) => new()
    {
        Id = p.Id,
        Vorname = p.Vorname.Trim(),
        Nachname = p.Nachname.Trim(),
        Geburtsname = Leer(p.Geburtsname),
        Geschlecht = p.Geschlecht,
        Geburtsdatum = Leer(p.Geburtsdatum),
        Geburtsort = Leer(p.Geburtsort),
        Sterbedatum = Leer(p.Sterbedatum),
        Sterbeort = Leer(p.Sterbeort),
        Notizen = Leer(p.Notizen),
        VaterId = p.VaterId,
        MutterId = p.MutterId,
    };

    private static string? Leer(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
