using System.Text.RegularExpressions;
using Ahnenbaum.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

public sealed partial class DatabaseDescriptionTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-description-").FullName;
    private readonly string path;

    public DatabaseDescriptionTests() => path = Path.Combine(directory, "test.abdb");

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private FamilyTreeDbContext Open()
    {
        var db = new FamilyTreeDbContext(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options);
        DatabaseMigrator.Migrate(db);
        return db;
    }

    [GeneratedRegex("```sql\n(.+?)```", RegexOptions.Singleline)]
    private static partial Regex Example();

    [GeneratedRegex("`([^`]+)`")]
    private static partial Regex Name();

    private List<List<object>> Run(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Only the examples of the description and the texts of this test.
        command.CommandText = sql;
#pragma warning restore CA2100
        using var reader = command.ExecuteReader();
        var rows = new List<List<object>>();
        while (reader.Read())
        {
            rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetValue)]);
        }

        return rows;
    }

    [Fact]
    public void Describes_every_table_and_column()
    {
        using var db = Open();
        var sections = DatabaseDescription.Text.ReplaceLineEndings("\n").Split("\n### ");
        var missing = new List<string>();
        foreach (var table in Run("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '\\_\\_EF%' ESCAPE '\\'").Select(r => (string)r[0]))
        {
            var section = sections.Skip(1).FirstOrDefault(s => s.Split('\n')[0].Split(", ").Contains(table)) ?? "";
            missing.AddRange(Run($"SELECT name FROM pragma_table_info('{table}')").Select(r => (string)r[0])
                .Where(c => c != "Id" && !section.Contains($"`{c}`", StringComparison.Ordinal)).Select(c => $"{table}.{c}"));
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void Describes_no_table_or_column_that_is_gone()
    {
        using var db = Open();
        var tables = Run("SELECT name FROM sqlite_master WHERE type = 'table'").Select(r => (string)r[0]).ToHashSet();
        var text = DatabaseDescription.Text.ReplaceLineEndings("\n");
        var sections = text[text.IndexOf("\n### ", StringComparison.Ordinal)..text.IndexOf("\n## Dates", StringComparison.Ordinal)].Split("\n### ").Skip(1);
        foreach (var section in sections.Where(s => !s.StartsWith("Other tables", StringComparison.Ordinal)))
        {
            var described = section.Split('\n')[0].Split(", ");
            Assert.All(described, t => Assert.Contains(t, tables));

            // The first cell of each row of a table names columns.
            var columns = described.SelectMany(t => Run($"SELECT name FROM pragma_table_info('{t}')")).Select(r => (string)r[0]).ToHashSet();
            var cells = section.Split('\n').Where(l => l.StartsWith("| `", StringComparison.Ordinal)).Select(l => l.Split('|')[1]);
            Assert.All(cells.SelectMany(c => Name().Matches(c)), m => Assert.Contains(m.Groups[1].Value, columns));
        }
    }

    [Fact]
    public void Is_of_the_newest_format()
    {
        // After a new migration: bring DatabaseDescription.md up to date, also where only the meaning of a value changed, then its version.
        using var db = Open();
        Assert.Contains($"Version of the format described here: `{db.Database.GetMigrations().Last()}`.", DatabaseDescription.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Names_the_numbers_as_the_app_does()
    {
        Assert.Contains($"{(int)Sex.Unknown} = unknown, {(int)Sex.Male} = male, {(int)Sex.Female} = female", DatabaseDescription.Text, StringComparison.Ordinal);
        Assert.Contains($"{(int)Certainty.Sure} = sure, {(int)Certainty.SpellingDoubts} = the spelling is doubtful, {(int)Certainty.Doubts} = the value", DatabaseDescription.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_examples_work()
    {
        var added = new DateTime(2026, 12, 20, 10, 30, 5, DateTimeKind.Utc).AddTicks(1234560);
        var whole = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
        using (var db = Open())
        {
            db.People.Add(new Person { Id = 3, FirstName = "Otto" });
            db.People.Add(new Person { Id = 2, FirstName = "John", FatherId = 3 });
            db.People.Add(new Person { Id = 1, FirstNames = ["Anna", "Maria"], LastName = new LastName { Name = "Doe" }, FatherId = 2 });
            db.Photos.Add(new PersonPhoto { PersonId = 1, UpdatedAt = added, Position = 1 });
            db.Photos.Add(new PersonPhoto { PersonId = 1, UpdatedAt = whole, Position = 0 });
            db.SaveChanges();
        }

        var examples = Example().Matches(DatabaseDescription.Text.ReplaceLineEndings("\n")).Select(m => Run(m.Groups[1].Value)).ToList();

        Assert.Equal(3, examples.Count);
        Assert.Contains(examples[0], r => r[1] is "Anna Maria" && r[2] is "Doe");
        Assert.Equal([(1L, 2L), (2L, 3L)], examples[1].Select(r => ((long)r[0], (long)r[1])));
        Assert.Equal([$"images/{PhotoFiles.FileName(1, whole)}", $"images/{PhotoFiles.FileName(1, added)}"], examples[2].Select(r => (string)r[1]));
    }

    [Fact]
    public void Is_written_next_to_the_database_when_it_changed()
    {
        Assert.True(DatabaseDescription.WriteNextTo(path));
        Assert.False(DatabaseDescription.WriteNextTo(path));
        Assert.Equal(DatabaseDescription.Text, File.ReadAllText(Path.Combine(directory, "test.abdb.md")));

        File.WriteAllText(path + ".md", "of an older version");
        Assert.True(DatabaseDescription.WriteNextTo(path));
        Assert.Equal(DatabaseDescription.Text, File.ReadAllText(path + ".md"));
    }
}
