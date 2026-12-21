using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Data;

public class FamilyTreeDbContext(DbContextOptions<FamilyTreeDbContext> options) : DbContext(options)
{
    public DbSet<Person> People => Set<Person>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var person = modelBuilder.Entity<Person>();
        person.ToTable("People");
        person.Ignore(p => p.FullName);
        person.Ignore(p => p.LifeDates);

        // When a person is deleted, their children only lose the reference to them.
        person.HasOne(p => p.Father).WithMany().HasForeignKey(p => p.FatherId).OnDelete(DeleteBehavior.SetNull);
        person.HasOne(p => p.Mother).WithMany().HasForeignKey(p => p.MotherId).OnDelete(DeleteBehavior.SetNull);
    }
}
