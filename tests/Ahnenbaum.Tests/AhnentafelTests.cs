using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class AhnentafelTests
{
    private static Person P(int id, int? vater = null, int? mutter = null) =>
        new() { Id = id, Vorname = $"Person{id}", VaterId = vater, MutterId = mutter };

    [Fact]
    public void Nummeriert_nach_Kekule()
    {
        var personen = new[] { P(1, 2, 3), P(2, 4, 5), P(3), P(4), P(5, null, 6), P(6) }.ToDictionary(p => p.Id);

        var ahnen = Ahnentafel.Erstelle(personen, 1);

        Assert.Equal(new long[] { 1, 2, 3, 4, 5, 11 }, ahnen.Select(a => a.Nummer));
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, ahnen.Select(a => a.Person.Id));
        Assert.Equal(3, ahnen.Single(a => a.Nummer == 11).Generation);
    }

    [Fact]
    public void Ahnenschwund_fuehrt_Person_unter_mehreren_Nummern()
    {
        // Eltern 2 und 3 sind Geschwister mit gemeinsamen Eltern 4 und 5.
        var personen = new[] { P(1, 2, 3), P(2, 4, 5), P(3, 4, 5), P(4), P(5) }.ToDictionary(p => p.Id);

        var ahnen = Ahnentafel.Erstelle(personen, 1);

        Assert.Equal(new long[] { 1, 2, 3, 4, 5, 6, 7 }, ahnen.Select(a => a.Nummer));
        Assert.Equal(2, ahnen.Count(a => a.Person.Id == 4));
    }

    [Fact]
    public void Zyklus_in_fehlerhaften_Daten_bricht_ab()
    {
        var personen = new[] { P(1, 2), P(2, 1) }.ToDictionary(p => p.Id);

        var ahnen = Ahnentafel.Erstelle(personen, 1);

        Assert.Equal(new long[] { 1, 2 }, ahnen.Select(a => a.Nummer));
    }

    [Fact]
    public void Unbekannte_Person_liefert_leere_Liste() =>
        Assert.Empty(Ahnentafel.Erstelle(new Dictionary<int, Person>(), 42));

    [Fact]
    public void Findet_alle_Nachkommen()
    {
        var personen = new[] { P(1), P(2, 1), P(3, null, 2), P(4, 3), P(5) };

        Assert.Equal(new[] { 2, 3, 4 }, Ahnentafel.Nachkommen(personen, 1).Order());
    }

    [Theory]
    [InlineData(1, "Proband")]
    [InlineData(2, "Vater")]
    [InlineData(3, "Mutter")]
    [InlineData(5, "Großmutter")]
    [InlineData(8, "Urgroßvater")]
    [InlineData(17, "Ururgroßmutter")]
    public void Bezeichnung_der_Beziehung(long nummer, string erwartet) =>
        Assert.Equal(erwartet, Ahnentafel.Bezeichnung(nummer));
}
