using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Data;

public class AhnenbaumDbContext(DbContextOptions<AhnenbaumDbContext> options) : DbContext(options)
{
    public DbSet<Person> Personen => Set<Person>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var person = modelBuilder.Entity<Person>();
        person.ToTable("Personen");
        person.Ignore(p => p.VollerName);
        person.Ignore(p => p.Lebensdaten);

        // Wird eine Person gelöscht, verlieren ihre Kinder nur den Verweis auf sie.
        person.HasOne(p => p.Vater).WithMany().HasForeignKey(p => p.VaterId).OnDelete(DeleteBehavior.SetNull);
        person.HasOne(p => p.Mutter).WithMany().HasForeignKey(p => p.MutterId).OnDelete(DeleteBehavior.SetNull);
    }
}
