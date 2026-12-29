using Ahnenbaum.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ahnenbaum.Tests;

public sealed class DatabaseMigratorTests : IDisposable
{
    // In a folder of its own, as the photo files go next to the database.
    private readonly string path = Path.Combine(Directory.CreateTempSubdirectory("ahnenbaum-migrate-").FullName, "test.abdb");

    private string ConnectionString => $"Data Source={path};Pooling=False";

    private FamilyTreeDbContext Context() =>
        new(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite(ConnectionString).Options);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);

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

        var backup = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + ".before-NormalizeDates-*.abdb"));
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
    public void Writes_the_photos_of_an_older_database_to_files_before_dropping_them()
    {
        using (var db = Context())
        {
            db.GetService<IMigrator>().Migrate(db.Database.GetMigrations().Single(m => m.EndsWith("_AddGroups", StringComparison.Ordinal)));
        }

        Sql("""
            INSERT INTO People (Id, FirstNames, Sex) VALUES (1, '["John"]', 1), (2, '["Mary"]', 2);
            INSERT INTO Photos (PersonId, Data, UpdatedAt) VALUES (1, X'FFD8FFE00102', '2026-12-20 10:30:00.1234567'), (2, X'FFD8FFE00304', '2026-12-21 08:00:00');
            """);

        Migrate();

        var folder = Path.Combine(Path.GetDirectoryName(path)!, PhotoFiles.FolderName);
        using var after = Context();
        var photos = after.Photos.OrderBy(p => p.PersonId).ToList();
        Assert.Equal(2, photos.Count);
        Assert.Equal([0xFF, 0xD8, 0xFF, 0xE0, 1, 2], File.ReadAllBytes(PhotoFiles.PathOf(folder, 1, photos[0].UpdatedAt)));
        Assert.Equal([0xFF, 0xD8, 0xFF, 0xE0, 3, 4], File.ReadAllBytes(PhotoFiles.PathOf(folder, 2, photos[1].UpdatedAt)));
        Assert.Equal(new DateTime(2026, 12, 20, 10, 30, 0).AddTicks(1234567), photos[0].UpdatedAt);
        Assert.True(File.Exists(Path.ChangeExtension(path, null) + ".before-MovePhotosToFiles.abdb"));
        Assert.Equal(0, after.Database.SqlQueryRaw<int>("SELECT freelist_count AS Value FROM pragma_freelist_count").Single());
    }

    [Fact]
    public void Deletes_only_photo_files_that_no_database_in_the_folder_uses()
    {
        Migrate();
        Sql("""
            INSERT INTO People (Id, FirstNames, Sex) VALUES (1, '["John"]', 1), (2, '["Mary"]', 2);
            INSERT INTO Photos (PersonId, UpdatedAt, Position) VALUES (1, '2026-12-20 10:30:00', 0);
            """);
        var folder = Path.Combine(Path.GetDirectoryName(path)!, PhotoFiles.FolderName);
        var used = new DateTime(2026, 12, 20, 10, 30, 0);
        var older = new DateTime(2026, 12, 19, 9, 0, 0);
        PhotoFiles.Write(folder, 1, used, [0xFF, 0xD8, 0xFF]);
        PhotoFiles.Write(folder, 1, older, [0xFF, 0xD8, 0xFF]);
        PhotoFiles.Write(folder, 2, older, [0xFF, 0xD8, 0xFF]);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a photo");

        // A safety copy still points to Mary's older photo.
        using (var db = Context())
        {
            DatabaseMigrator.BackUp(db, "Import-test");
        }

        Sql("DELETE FROM Photos; INSERT INTO Photos (PersonId, UpdatedAt, Position) VALUES (1, '2026-12-20 10:30:00', 0);");
        var copy = new SqliteConnectionStringBuilder { DataSource = Path.ChangeExtension(path, null) + ".before-Import-test.abdb", Pooling = false };
        using (var connection = new SqliteConnection(copy.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO Photos (PersonId, UpdatedAt, Position) VALUES (2, '2026-12-19 09:00:00', 0)";
            command.ExecuteNonQuery();
        }

        Assert.Equal(1, PhotoFiles.DeleteUnused(path));
        Assert.True(File.Exists(PhotoFiles.PathOf(folder, 1, used)));
        Assert.False(File.Exists(PhotoFiles.PathOf(folder, 1, older)));
        Assert.True(File.Exists(PhotoFiles.PathOf(folder, 2, older)));
        Assert.True(File.Exists(Path.Combine(folder, "notes.txt")));
    }

    [Fact]
    public void Keeps_an_older_copy_and_makes_a_new_one_next_to_it()
    {
        Migrate();
        string first, second;
        using (var db = Context())
        {
            first = DatabaseMigrator.BackUp(db, "Two-copies")!;
        }

        Sql("INSERT INTO People (Id, FirstNames, Sex) VALUES (1, '[\"John\"]', 1)");
        using (var db = Context())
        {
            second = DatabaseMigrator.BackUp(db, "Two-copies")!;
        }

        try
        {
            Assert.EndsWith(".before-Two-copies-2.abdb", second, StringComparison.Ordinal);
            Assert.Equal((0L, 1L), (PeopleIn(first), PeopleIn(second)));
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
        }

        static long PeopleIn(string copy)
        {
            using var connection = new SqliteConnection($"Data Source={copy};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM People";
            return (long)command.ExecuteScalar()!;
        }
    }

    [Fact]
    public void Refuses_a_database_of_a_newer_version()
    {
        Migrate();
        Sql("INSERT INTO __EFMigrationsHistory VALUES ('29990101000000_Future', '99.0.0')");
        Assert.Contains("newer version", Assert.Throws<InvalidOperationException>(Migrate).Message, StringComparison.Ordinal);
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
