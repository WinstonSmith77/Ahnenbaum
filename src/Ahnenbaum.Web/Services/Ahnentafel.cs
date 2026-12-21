using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>Ein Eintrag der Ahnentafel mit Kekulé-Nummer (Proband 1, Vater 2n, Mutter 2n+1).</summary>
public record Ahn(long Nummer, int Generation, Person Person);

public static class Ahnentafel
{
    /// <summary>
    /// Sammelt alle bekannten Ahnen einer Person, sortiert nach Kekulé-Nummer.
    /// Kommt eine Person mehrfach vor (Ahnenschwund), erscheint sie unter jeder Nummer.
    /// </summary>
    public static IReadOnlyList<Ahn> Erstelle(IReadOnlyDictionary<int, Person> personen, int probandId, int maxGenerationen = 62)
    {
        var ergebnis = new List<Ahn>();
        if (!personen.TryGetValue(probandId, out var proband))
            return ergebnis;

        var pfad = new HashSet<int>();
        Besuche(proband, 1, 0);
        ergebnis.Sort((a, b) => a.Nummer.CompareTo(b.Nummer));
        return ergebnis;

        void Besuche(Person person, long nummer, int generation)
        {
            // Schutz gegen fehlerhafte Daten, in denen jemand sein eigener Vorfahr wäre.
            if (!pfad.Add(person.Id))
                return;

            ergebnis.Add(new Ahn(nummer, generation, person));
            if (generation < maxGenerationen)
            {
                if (person.VaterId is int vaterId && personen.TryGetValue(vaterId, out var vater))
                    Besuche(vater, nummer * 2, generation + 1);
                if (person.MutterId is int mutterId && personen.TryGetValue(mutterId, out var mutter))
                    Besuche(mutter, nummer * 2 + 1, generation + 1);
            }

            pfad.Remove(person.Id);
        }
    }

    /// <summary>Liefert die Ids aller Nachkommen einer Person (ohne die Person selbst).</summary>
    public static HashSet<int> Nachkommen(IEnumerable<Person> personen, int personId)
    {
        var kinderVon = personen
            .SelectMany(p => new[] { (Elternteil: p.VaterId, Kind: p.Id), (Elternteil: p.MutterId, Kind: p.Id) })
            .Where(x => x.Elternteil is not null)
            .ToLookup(x => x.Elternteil!.Value, x => x.Kind);

        var gefunden = new HashSet<int>();
        var offen = new Stack<int>();
        offen.Push(personId);
        while (offen.Count > 0)
        {
            foreach (var kind in kinderVon[offen.Pop()])
            {
                if (kind != personId && gefunden.Add(kind))
                    offen.Push(kind);
            }
        }

        return gefunden;
    }

    public static string Bezeichnung(long nummer)
    {
        if (nummer == 1) return "Proband";
        var generation = (int)(63 - long.LeadingZeroCount(nummer));
        var maennlich = nummer % 2 == 0;
        return generation switch
        {
            1 => maennlich ? "Vater" : "Mutter",
            2 => maennlich ? "Großvater" : "Großmutter",
            _ => "Ur" + string.Concat(Enumerable.Repeat("ur", generation - 3)) + (maennlich ? "großvater" : "großmutter"),
        };
    }
}
