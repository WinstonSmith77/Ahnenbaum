using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Data;

public class FamilyTreeDbContext(DbContextOptions<FamilyTreeDbContext> options) : DbContext(options)
{
    public DbSet<Person> People => Set<Person>();
    public DbSet<Marriage> Marriages => Set<Marriage>();
    public DbSet<LastName> LastNames => Set<LastName>();
    public DbSet<PersonPhoto> Photos => Set<PersonPhoto>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var person = modelBuilder.Entity<Person>();
        person.ToTable("People");
        person.Ignore(p => p.FullName);
        person.Ignore(p => p.CallName);
        person.Ignore(p => p.ShortName);
        person.Ignore(p => p.LifeDates);

        // When a person is deleted, their children only lose the reference to them.
        person.HasOne(p => p.Father).WithMany().HasForeignKey(p => p.FatherId).OnDelete(DeleteBehavior.SetNull);
        person.HasOne(p => p.Mother).WithMany().HasForeignKey(p => p.MotherId).OnDelete(DeleteBehavior.SetNull);

        // A name in use cannot be deleted.
        person.HasOne(p => p.LastName).WithMany().HasForeignKey(p => p.LastNameId).OnDelete(DeleteBehavior.Restrict);
        person.HasOne(p => p.BirthName).WithMany().HasForeignKey(p => p.BirthNameId).OnDelete(DeleteBehavior.Restrict);

        var lastName = modelBuilder.Entity<LastName>();
        lastName.ToTable("LastNames");
        lastName.Property(n => n.Name).UseCollation("NOCASE");
        lastName.HasIndex(n => n.Name).IsUnique();

        // A marriage only exists as long as both spouses do.
        var marriage = modelBuilder.Entity<Marriage>();
        marriage.ToTable("Marriages");
        marriage.HasOne(m => m.Person1).WithMany().HasForeignKey(m => m.Person1Id).OnDelete(DeleteBehavior.Cascade);
        marriage.HasOne(m => m.Person2).WithMany().HasForeignKey(m => m.Person2Id).OnDelete(DeleteBehavior.Cascade);

        // The photo goes together with its person.
        var photo = modelBuilder.Entity<PersonPhoto>();
        photo.ToTable("Photos");
        photo.HasKey(p => p.PersonId);
        photo.HasOne(p => p.Person).WithOne().HasForeignKey<PersonPhoto>(p => p.PersonId).OnDelete(DeleteBehavior.Cascade);
    }
}
