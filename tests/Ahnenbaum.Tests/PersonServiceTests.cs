using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class PersonServiceTests : IDisposable
{
    private readonly string pfad = Path.Combine(Path.GetTempPath(), $"ahnenbaum-test-{Guid.NewGuid()}.db");
    private readonly PersonService service;

    public PersonServiceTests()
    {
        var options = new DbContextOptionsBuilder<AhnenbaumDbContext>().UseSqlite($"Data Source={pfad};Pooling=False").Options;
        var factory = new Factory(options);
        factory.CreateDbContext().Database.EnsureCreated();
        service = new PersonService(factory);
    }

    public void Dispose() => File.Delete(pfad);

    private async Task<Person> Neu(string vorname, int? vater = null, int? mutter = null)
    {
        var p = new Person { Vorname = vorname, Nachname = "Muster", VaterId = vater, MutterId = mutter };
        Assert.Null(await service.SpeichernAsync(p));
        return p;
    }

    [Fact]
    public async Task Speichert_und_liefert_Ahnen()
    {
        var opa = await Neu("Otto");
        var vater = await Neu("Hans", opa.Id);
        var kind = await Neu("Erika", vater.Id);

        var ahnen = await service.AhnenAsync(kind.Id);

        Assert.Equal(new[] { "Erika", "Hans", "Otto" }, ahnen.Select(a => a.Person.Vorname));
        Assert.Equal(new long[] { 1, 2, 4 }, ahnen.Select(a => a.Nummer));
    }

    [Fact]
    public async Task Verhindert_Nachkommen_als_Elternteil()
    {
        var vater = await Neu("Hans");
        var kind = await Neu("Erika", vater.Id);

        vater.VaterId = kind.Id;
        var fehler = await service.SpeichernAsync(vater);

        Assert.NotNull(fehler);
        Assert.Null((await service.FindeAsync(vater.Id))!.VaterId);
        Assert.DoesNotContain(await service.MoeglicheElternAsync(vater.Id), p => p.Id == kind.Id || p.Id == vater.Id);
    }

    [Fact]
    public async Task Loeschen_entfernt_Verweise_der_Kinder()
    {
        var vater = await Neu("Hans");
        var kind = await Neu("Erika", vater.Id);

        await service.LoeschenAsync(vater.Id);

        Assert.Null(await service.FindeAsync(vater.Id));
        Assert.Null((await service.FindeAsync(kind.Id))!.VaterId);
    }

    private sealed class Factory(DbContextOptions<AhnenbaumDbContext> options) : IDbContextFactory<AhnenbaumDbContext>
    {
        public AhnenbaumDbContext CreateDbContext() => new(options);
    }
}
