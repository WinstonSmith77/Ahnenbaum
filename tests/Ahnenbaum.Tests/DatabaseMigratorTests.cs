using Ahnenbaum.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed class DatabaseMigratorTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"ahnenbaum-migrate-{Guid.NewGuid()}.db");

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

    [Fact]
    public void Adopts_database_created_before_migrations_with_spouses()
    {
        using (var db = Context())
        {
            db.Database.EnsureCreated();
            db.People.AddRange(new Person { Id = 1, FirstName = "John" }, new Person { Id = 2, FirstName = "Mary" });
            db.Marriages.Add(new Marriage { Person1Id = 1, Person2Id = 2 });
            db.SaveChanges();
        }

        Migrate();

        using var after = Context();
        Assert.Empty(after.Database.GetPendingMigrations());
        Assert.Equal(2, after.People.Count());
        Assert.Single(after.Marriages);
    }

    [Fact]
    public void Adds_marriages_to_database_from_before_spouses()
    {
        // The schema as EnsureCreated made it before marriages existed.
        Sql("""
            CREATE TABLE "People" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_People" PRIMARY KEY AUTOINCREMENT,
                "FirstName" TEXT NOT NULL, "LastName" TEXT NOT NULL, "BirthName" TEXT NULL, "Sex" INTEGER NOT NULL,
                "BirthDate" TEXT NULL, "BirthPlace" TEXT NULL, "DeathDate" TEXT NULL, "DeathPlace" TEXT NULL, "Notes" TEXT NULL,
                "FatherId" INTEGER NULL, "MotherId" INTEGER NULL,
                CONSTRAINT "FK_People_People_FatherId" FOREIGN KEY ("FatherId") REFERENCES "People" ("Id") ON DELETE SET NULL,
                CONSTRAINT "FK_People_People_MotherId" FOREIGN KEY ("MotherId") REFERENCES "People" ("Id") ON DELETE SET NULL);
            CREATE INDEX "IX_People_FatherId" ON "People" ("FatherId");
            CREATE INDEX "IX_People_MotherId" ON "People" ("MotherId");
            INSERT INTO "People" ("FirstName", "LastName", "Sex") VALUES ('John', 'Doe', 1), ('Mary', 'Doe', 2);
            """);

        Migrate();

        using var db = Context();
        Assert.Empty(db.Database.GetPendingMigrations());
        Assert.Equal(new[] { "John", "Mary" }, db.People.OrderBy(p => p.Id).Select(p => p.FirstName));
        db.Marriages.Add(new Marriage { Person1Id = 1, Person2Id = 2 });
        db.SaveChanges();
        Assert.Single(db.Marriages);
    }
}
