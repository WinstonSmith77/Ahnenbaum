using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Data;

public class FamilyTreeDbContext(DbContextOptions<FamilyTreeDbContext> options) : DbContext(options)
{
    public DbSet<Person> People => Set<Person>();
    public DbSet<Marriage> Marriages => Set<Marriage>();
    public DbSet<LastName> LastNames => Set<LastName>();
    public DbSet<PersonPhoto> Photos => Set<PersonPhoto>();
    public DbSet<MarriagePhoto> MarriagePhotos => Set<MarriagePhoto>();
    public DbSet<PersonGroup> Groups => Set<PersonGroup>();
    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();
    public DbSet<Nickname> Nicknames => Set<Nickname>();
    public DbSet<PlacePosition> PlacePositions => Set<PlacePosition>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var person = modelBuilder.Entity<Person>();
        person.ToTable("People");
        person.Ignore(p => p.FullName);
        person.Ignore(p => p.CallName);
        person.Ignore(p => p.ShortName);
        person.Ignore(p => p.LifeDates);
        person.Ignore(p => p.ParentIds);
        person.ComplexProperty(p => p.Certainty);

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

        // The photos go together with their person. Person and time name the file, so they are unique.
        var photo = modelBuilder.Entity<PersonPhoto>();
        photo.ToTable("Photos");
        photo.Property(p => p.SavedName).HasColumnName("FileName");
        photo.HasOne(p => p.Person).WithMany().HasForeignKey(p => p.PersonId).OnDelete(DeleteBehavior.Cascade);
        photo.HasIndex(p => new { p.PersonId, p.UpdatedAt }).IsUnique();

        var marriagePhoto = modelBuilder.Entity<MarriagePhoto>();
        marriagePhoto.ToTable("MarriagePhotos");
        marriagePhoto.Property(p => p.SavedName).HasColumnName("FileName");
        marriagePhoto.HasOne(p => p.Marriage).WithMany().HasForeignKey(p => p.MarriageId).OnDelete(DeleteBehavior.Cascade);
        marriagePhoto.HasIndex(p => new { p.MarriageId, p.UpdatedAt }).IsUnique();

        var group = modelBuilder.Entity<PersonGroup>();
        group.ToTable("Groups");
        group.Property(g => g.Name).UseCollation("NOCASE");
        group.HasIndex(g => g.Name).IsUnique();

        // Memberships and nicknames go together with their group or person.
        var member = modelBuilder.Entity<GroupMember>();
        member.ToTable("GroupMembers");
        member.HasOne(m => m.Group).WithMany().HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);
        member.HasOne(m => m.Person).WithMany().HasForeignKey(m => m.PersonId).OnDelete(DeleteBehavior.Cascade);
        member.HasIndex(m => new { m.GroupId, m.PersonId }).IsUnique();

        var nickname = modelBuilder.Entity<Nickname>();
        nickname.ToTable("Nicknames");
        nickname.HasOne(n => n.Group).WithMany().HasForeignKey(n => n.GroupId).OnDelete(DeleteBehavior.Cascade);
        nickname.HasOne(n => n.Person).WithMany().HasForeignKey(n => n.PersonId).OnDelete(DeleteBehavior.Cascade);
        nickname.HasIndex(n => new { n.GroupId, n.PersonId }).IsUnique();

        var position = modelBuilder.Entity<PlacePosition>();
        position.ToTable("PlacePositions");
        position.HasIndex(p => p.Name).IsUnique();
    }
}
