using Ahnenbaum.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ahnenbaum.Tests;

public sealed class DatabaseMigratorTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"ahnenbaum-migrate-{Guid.NewGuid()}.abdb");

    private string ConnectionString => $"Data Source={path};Pooling=False";

    private FamilyTreeDbContext Context() =>
        new(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite(ConnectionString).Options);

    public void Dispose() => File.Delete(path);

    private void Sql(string sql)
    {
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private List<string> AppliedMigrations()
    {
        using var db = Context();
        return db.Database.GetAppliedMigrations().ToList();
    }

    private void Migrate()
    {
        using var db = Context();
        DatabaseMigrator.Migrate(db);
    }

    [Fact]
    public void Converts_existing_dates_once_and_keeps_unclear_ones_with_a_backup()
    {
        Migrate();
        Sql("""
            INSERT INTO People (Id, FirstNames, Sex, BirthDate, DeathDate) VALUES (1, '["John"]', 1, 'about 1850', 'spring 1910'), (2, '["Mary"]', 2, '1852', NULL);
            INSERT INTO Marriages (Person1Id, Person2Id, Date, Divorced) VALUES (1, 2, '12.3.1875', 0);
            """);

        using (var db = Context())
        {
            Assert.Equal(2, DatabaseMigrator.Migrate(db));
        }

        using (var db = Context())
        {
            var john = db.People.Single(p => p.Id == 1);
            Assert.Equal(("ABT 1850", "spring 1910"), (john.BirthDate, john.DeathDate));
            Assert.Equal("1852", db.People.Single(p => p.Id == 2).BirthDate);
            Assert.Equal("12 MAR 1875", db.Marriages.Single().Date);
            Assert.Equal(0, DatabaseMigrator.Migrate(db));
        }

        var backup = Path.ChangeExtension(path, null) + ".before-NormalizeDates.abdb";
        Assert.True(File.Exists(backup));
        File.Delete(backup);
    }

    [Fact]
    public void Creates_a_new_database()
    {
        Migrate();

        using var db = Context();
        Assert.Empty(db.Database.GetPendingMigrations());
        Assert.Empty(db.People);
        Assert.Empty(db.Marriages);
    }

    [Fact]
    public void Running_twice_changes_nothing()
    {
        Migrate();
        var first = AppliedMigrations();

        Migrate();

        Assert.Equal(first, AppliedMigrations());
    }

    // The schema as EnsureCreated made it before migrations existed, without and with marriages.
    private const string OldPeopleTable = """
        CREATE TABLE "People" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_People" PRIMARY KEY AUTOINCREMENT,
            "FirstName" TEXT NOT NULL, "LastName" TEXT NOT NULL, "BirthName" TEXT NULL, "Sex" INTEGER NOT NULL,
            "BirthDate" TEXT NULL, "BirthPlace" TEXT NULL, "DeathDate" TEXT NULL, "DeathPlace" TEXT NULL, "Notes" TEXT NULL,
            "FatherId" INTEGER NULL, "MotherId" INTEGER NULL,
            CONSTRAINT "FK_People_People_FatherId" FOREIGN KEY ("FatherId") REFERENCES "People" ("Id") ON DELETE SET NULL,
            CONSTRAINT "FK_People_People_MotherId" FOREIGN KEY ("MotherId") REFERENCES "People" ("Id") ON DELETE SET NULL);
        CREATE INDEX "IX_People_FatherId" ON "People" ("FatherId");
        CREATE INDEX "IX_People_MotherId" ON "People" ("MotherId");
        """;

    private const string OldMarriagesTable = """
        CREATE TABLE "Marriages" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_Marriages" PRIMARY KEY AUTOINCREMENT,
            "Person1Id" INTEGER NOT NULL, "Person2Id" INTEGER NOT NULL, "Date" TEXT NULL, "Place" TEXT NULL,
            "Divorced" INTEGER NOT NULL, "DivorceDate" TEXT NULL,
            CONSTRAINT "FK_Marriages_People_Person1Id" FOREIGN KEY ("Person1Id") REFERENCES "People" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_Marriages_People_Person2Id" FOREIGN KEY ("Person2Id") REFERENCES "People" ("Id") ON DELETE CASCADE);
        CREATE INDEX "IX_Marriages_Person1Id" ON "Marriages" ("Person1Id");
        CREATE INDEX "IX_Marriages_Person2Id" ON "Marriages" ("Person2Id");
        """;

    private const string OldPeople = """
        INSERT INTO "People" ("FirstName", "LastName", "BirthName", "Sex") VALUES
            ('John', 'Doe', NULL, 1), ('Mary', 'doe ', 'Smith', 2), ('Baby', '', NULL, 0);
        """;

    private void AssertNamesMoved()
    {
        using var db = Context();
        var people = db.People.Include(p => p.LastName).Include(p => p.BirthName).OrderBy(p => p.Id).ToList();
        Assert.Equal(["John Doe", "Mary Doe", "Baby"], people.Select(p => p.FullName));
        Assert.Equal(people[0].LastNameId, people[1].LastNameId);
        Assert.Equal("Smith", people[1].BirthName!.Name);
        Assert.Null(people[2].LastNameId);
        Assert.Equal(["Doe", "Smith"], db.LastNames.OrderBy(n => n.Name).Select(n => n.Name));
    }

    [Fact]
    public void Adopts_database_created_before_migrations_with_spouses()
    {
        Sql(OldPeopleTable + OldMarriagesTable + OldPeople + """
            INSERT INTO "Marriages" ("Person1Id", "Person2Id", "Divorced") VALUES (1, 2, 0);
            """);

        Migrate();

        using var after = Context();
        Assert.Empty(after.Database.GetPendingMigrations());
        Assert.Single(after.Marriages);
        AssertNamesMoved();
    }

    [Fact]
    public void Adds_marriages_and_last_names_to_database_from_before_spouses()
    {
        Sql(OldPeopleTable + OldPeople);

        Migrate();

        using var db = Context();
        Assert.Empty(db.Database.GetPendingMigrations());
        db.Marriages.Add(new Marriage { Person1Id = 1, Person2Id = 2 });
        db.SaveChanges();
        Assert.Single(db.Marriages);
        AssertNamesMoved();
    }

    [Fact]
    public void Moves_names_of_a_migrated_database_and_keeps_a_backup()
    {
        using (var db = Context())
        {
            db.GetService<IMigrator>().Migrate(db.Database.GetMigrations().Single(m => m.EndsWith("_AddMarriages", StringComparison.Ordinal)));
        }

        Sql(OldPeople);

        Migrate();

        AssertNamesMoved();
        var backup = Path.ChangeExtension(path, null) + ".before-AddLastNames.abdb";
        try
        {
            using var connection = new SqliteConnection($"Data Source={backup};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT group_concat(\"LastName\", ',') FROM \"People\"";
            Assert.Equal("Doe,doe ,", command.ExecuteScalar());
        }
        finally
        {
            File.Delete(backup);
        }
    }

    [Fact]
    public void Splits_first_names_at_the_spaces_and_joins_them_again_when_migrating_down()
    {
        using (var db = Context())
        {
            db.GetService<IMigrator>().Migrate(db.Database.GetMigrations().Single(m => m.EndsWith("_AddPhotos", StringComparison.Ordinal)));
        }

        Sql("""
            INSERT INTO People (Id, FirstName, Sex) VALUES (1, 'Jörg', 1), (2, '  Johann   Georg Wilhelm ', 1), (3, 'Anna-Lena "Leni" \x', 2);
            INSERT INTO People (Id, FirstName, Sex, FatherId, MotherId) VALUES (4, 'Kid' || char(9) || 'Two', 0, 1, 3);
            """);

        try
        {
            Migrate();

            using var db = Context();
            var people = db.People.OrderBy(p => p.Id).ToList();
            Assert.Equal(["Jörg"], people[0].FirstNames);
            Assert.Equal(["Johann", "Georg", "Wilhelm"], people[1].FirstNames);
            Assert.Equal(["Anna-Lena", "\"Leni\"", "\\x"], people[2].FirstNames);
            Assert.Equal(["Kid", "Two"], people[3].FirstNames);
            Assert.Equal((1, 3), (people[3].FatherId, people[3].MotherId));

            db.GetService<IMigrator>().Migrate(db.Database.GetMigrations().Single(m => m.EndsWith("_AddPhotos", StringComparison.Ordinal)));
            using var connection = new SqliteConnection(ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT group_concat(\"FirstName\", '/') FROM (SELECT \"FirstName\" FROM \"People\" ORDER BY \"Id\")";
            Assert.Equal("Jörg/Johann Georg Wilhelm/Anna-Lena \"Leni\" \\x/Kid Two", command.ExecuteScalar());
        }
        finally
        {
            File.Delete(Path.ChangeExtension(path, null) + ".before-AddFirstNames.abdb");
        }
    }

    [Fact]
    public void Migrating_down_restores_the_names()
    {
        Sql(OldPeopleTable + OldMarriagesTable + OldPeople);
        Migrate();

        using (var db = Context())
        {
            db.GetService<IMigrator>().Migrate(db.Database.GetMigrations().Single(m => m.EndsWith("_AddMarriages", StringComparison.Ordinal)));
        }

        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT group_concat(\"LastName\" || '/' || coalesce(\"BirthName\", '-'), ',') FROM \"People\"";
        Assert.Equal("Doe/-,Doe/Smith,/-", command.ExecuteScalar());
    }
}
