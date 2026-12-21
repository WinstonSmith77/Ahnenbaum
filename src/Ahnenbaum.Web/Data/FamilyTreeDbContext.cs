using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Data;

public class FamilyTreeDbContext(DbContextOptions<FamilyTreeDbContext> options) : DbContext(options)
{
    public DbSet<Person> People => Set<Person>();
    public DbSet<Marriage> Marriages => Set<Marriage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var person = modelBuilder.Entity<Person>();
        person.ToTable("People");
        person.Ignore(p => p.FullName);
        person.Ignore(p => p.LifeDates);

        // When a person is deleted, their children only lose the reference to them.
        person.HasOne(p => p.Father).WithMany().HasForeignKey(p => p.FatherId).OnDelete(DeleteBehavior.SetNull);
        person.HasOne(p => p.Mother).WithMany().HasForeignKey(p => p.MotherId).OnDelete(DeleteBehavior.SetNull);

        // A marriage only exists as long as both spouses do.
        var marriage = modelBuilder.Entity<Marriage>();
        marriage.ToTable("Marriages");
        marriage.HasOne(m => m.Person1).WithMany().HasForeignKey(m => m.Person1Id).OnDelete(DeleteBehavior.Cascade);
        marriage.HasOne(m => m.Person2).WithMany().HasForeignKey(m => m.Person2Id).OnDelete(DeleteBehavior.Cascade);
    }
}
