using System.Text.Json.Nodes;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.Data.Sqlite;

namespace Ahnenbaum.Tests;

/// <summary>
/// Checks with every column of every table filled that nothing is lost, by comparing the tables themselves. After a new column
/// <see cref="Every_column_is_filled"/> fails until it is filled here too, and then the others, where it was forgotten.
/// </summary>
public sealed class AllDataTests : IDisposable
{
    /// <summary>Positions on the map are not family data: they are not exported, and an import leaves them alone.</summary>
    private const string NotExported = "PlacePositions";

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-all-").FullName;
    private readonly string source;
    private readonly TestFactory factory;
    private readonly PersonService people;

    // Jane with her parents Mary and John, a couple. The ids are those that an import gives them, in the order of the file.
    public AllDataTests()
    {
        source = Path.Combine(directory, "source.abdb");
        factory = TestFactory.Migrated(source);
        people = new PersonService(factory);
        var time = new DateTime(2026, 12, 20, 10, 30, 5, DateTimeKind.Utc);
        using var db = factory.CreateDbContext();
        db.LastNames.AddRange(new LastName { Id = 1, Name = "Doe" }, new LastName { Id = 2, Name = "Roe" });
        db.People.AddRange(
            new Person
            {
                Id = 1, FirstNames = ["Jane", "Ann"], MainFirstName = "Ann", FirstNameCertainties = [Certainty.Doubts, Certainty.SpellingDoubts],
                LastNameId = 1, BirthNameId = 2, Sex = Sex.Female, FatherId = 2, MotherId = 3, Notes = "Made up",
                BirthDate = "12 MAR 1880", BirthPlace = "Springfield", DeathDate = "ABT 1950", DeathPlace = "Shelbyville",
                Certainty = new()
                {
                    LastName = Certainty.Doubts, BirthName = Certainty.SpellingDoubts, Sex = Certainty.Doubts, BirthDate = Certainty.SpellingDoubts,
                    BirthPlace = Certainty.Doubts, DeathDate = Certainty.SpellingDoubts, DeathPlace = Certainty.Doubts,
                },
            },
            new Person { Id = 2, FirstNames = ["John"], Sex = Sex.Male },
            new Person { Id = 3, FirstNames = ["Mary"], Sex = Sex.Female });
        db.Marriages.Add(new Marriage { Id = 1, Person1Id = 2, Person2Id = 3, Date = "1875", Place = "Ogdenville", Divorced = true, DivorceDate = "BEF 1890" });
        db.Groups.Add(new PersonGroup { Id = 1, Name = "Kids" });
        db.GroupMembers.Add(new GroupMember { Id = 1, GroupId = 1, PersonId = 1 });
        db.Nicknames.Add(new Nickname { Id = 1, GroupId = 1, PersonId = 2, Name = "Opa" });
        db.PlacePositions.Add(new PlacePosition { Name = "Springfield", Latitude = 39.8, Longitude = -89.6 });
        for (var i = 0; i < 2; i++)
        {
            var (photo, ofCouple) = (new PersonPhoto { Id = i + 1, PersonId = 1, Position = i, UpdatedAt = time.AddDays(i) },
                new MarriagePhoto { Id = i + 1, MarriageId = 1, Position = i, UpdatedAt = time.AddDays(i) });
            db.Photos.Add(photo);
            db.MarriagePhotos.Add(ofCouple);
            foreach (var name in new[] { photo.FileName, ofCouple.FileName })
            {
                Directory.CreateDirectory(Path.Combine(directory, PhotoFiles.FolderName));
                File.WriteAllBytes(Path.Combine(directory, PhotoFiles.FolderName, name), [.. Jpeg, (byte)i]);
            }
        }

        db.SaveChanges();
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    /// <summary>Every row of every table, with the names of its columns.</summary>
    private static Dictionary<string, List<Dictionary<string, object>>> Tables(string database)
    {
        using var connection = new SqliteConnection($"Data Source={database};Mode=ReadOnly;Pooling=False");
        connection.Open();
        return Read("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite%' AND name NOT GLOB '__EF*'").Select(r => (string)r["name"])
            .ToDictionary(t => t, t => Read($"SELECT * FROM \"{t}\" ORDER BY 1"));

        List<Dictionary<string, object>> Read(string sql)
        {
            using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Only the texts above with the names of the tables.
            command.CommandText = sql;
#pragma warning restore CA2100
            using var reader = command.ExecuteReader();
            var rows = new List<Dictionary<string, object>>();
            while (reader.Read())
            {
                rows.Add(Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName, reader.GetValue));
            }

            return rows;
        }
    }

    /// <summary>The tables as one text, to compare.</summary>
    private static string Text(string database, string? without = null) => string.Join('\n', Tables(database).Where(t => t.Key != without)
        .SelectMany(t => t.Value.Select(row => $"{t.Key}: {string.Join(", ", row.Select(c => FormattableString.Invariant($"{c.Key}={c.Value}")))}")));

    [Fact]
    public void Every_column_is_filled() =>
        Assert.Empty(Tables(source).SelectMany(t => t.Value.SelectMany(row => row.Keys).DefaultIfEmpty("(no row)").Distinct()
            .Where(column => t.Value.TrueForAll(row => row[column] is DBNull or 0L or "" or "[]")).Select(column => $"{t.Key}.{column}")));

    [Fact]
    public async Task Saving_an_unchanged_person_or_marriage_changes_nothing()
    {
        var before = Text(source);

        foreach (var person in await people.GetAllAsync())
        {
            Assert.Null(await people.SaveAsync(person));
        }

        Assert.Null(await people.SaveMarriageAsync((await people.FindMarriageAsync(1))!));
        Assert.Equal(before, Text(source));
    }

    [Fact]
    public async Task Export_and_import_keep_all_of_it()
    {
        var target = Path.Combine(Directory.CreateDirectory(Path.Combine(directory, "target")).FullName, "target.abdb");
        var (dump, error) = await JsonDumpService.ReadAsync(new MemoryStream(await new JsonDumpService(factory).ExportAsync()));
        Assert.Null(error);

        await new JsonDumpService(TestFactory.Migrated(target)).ImportAsync(dump!);

        Assert.Equal(Text(source, NotExported), Text(target));
        Assert.Equal(Photos(source), Photos(target));

        static IEnumerable<(string, string)> Photos(string database) =>
            Directory.GetFiles(Path.Combine(Path.GetDirectoryName(database)!, PhotoFiles.FolderName)).Order(StringComparer.Ordinal)
                .Select(f => (Path.GetFileName(f), Convert.ToHexString(File.ReadAllBytes(f))));
    }

    [Fact]
    public async Task Undo_brings_back_every_table()
    {
        using var history = new ChangeHistory(factory);
        var before = Text(source);
        var tables = Tables(source).Keys;

        await history.RecordAsync(ChangeHistory.DeletePerson, () => Task.FromResult("everything"), async () =>
        {
            await using var connection = new SqliteConnection($"Data Source={source};Foreign Keys=False;Pooling=False");
            await connection.OpenAsync();
            foreach (var table in tables)
            {
                await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Only the names of the tables.
                command.CommandText = $"DELETE FROM \"{table}\"";
#pragma warning restore CA2100
                await command.ExecuteNonQueryAsync();
            }
        });
        Assert.Equal("", Text(source));

        Assert.Null(await history.UndoAsync());
        Assert.Equal(before, Text(source));
        Assert.Null(await history.RedoAsync());
        Assert.Equal("", Text(source));
    }

    /// <summary>Whatever is wrong in a file, it is refused with a message, or what is read from it can be imported.</summary>
    [Fact]
    public async Task A_damaged_export_never_ends_in_an_exception()
    {
        var export = await new JsonDumpService(factory).ExportAsync();
        var paths = new List<string>();
        Collect(JsonNode.Parse(export)!);
        Assert.InRange(paths.Count, 50, 500);

        // Hundreds of imports, each with a safety copy: several at a time, each into a database of its own, as writing to the disk is slow on some computers.
        const int Workers = 4;
        var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();
        await Task.WhenAll(Enumerable.Range(0, Workers).Select(worker => Task.Run(() => TryAsync(worker))));
        Assert.True(failures.IsEmpty, string.Join('\n', failures));

        async Task TryAsync(int worker)
        {
            var folder = Directory.CreateDirectory(Path.Combine(directory, $"damaged-{worker}")).FullName;
            var target = new JsonDumpService(TestFactory.Migrated(Path.Combine(folder, "target.abdb")));
            foreach (var path in paths.Where((_, i) => i % Workers == worker))
            {
                await TryValuesAsync(path, folder, target);
            }
        }

        async Task TryValuesAsync(string path, string folder, JsonDumpService target)
        {
            foreach (var value in new[] { "null", "[]", "{}", "[null]", "\"\"", "\" \"", "\"half an emoji\"", "-1", "0", "1", "99", "1e99", "true" })
            {
                var (parent, name) = Find(JsonNode.Parse(export)!, path);
                if (parent is JsonArray array)
                {
                    array[int.Parse(name, System.Globalization.CultureInfo.InvariantCulture)] = JsonNode.Parse(value);
                }
                else
                {
                    parent[name] = JsonNode.Parse(value);
                }

                try
                {
                    var (dump, error) = await JsonDumpService.ReadAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(parent.Root.ToJsonString().Replace("half an emoji", "\\uD800"))));
                    Assert.Equal(dump is null, error is not null);
                    if (dump is not null)
                    {
                        var copy = await target.ImportAsync(dump);
                        File.Delete(Path.Combine(folder, copy!));
                    }
                }
#pragma warning disable CA1031 // All of them are listed together.
                catch (Exception e)
#pragma warning restore CA1031
                {
                    failures.Enqueue($"{path} = {value}: {e.GetType().Name} {e.Message} {e.InnerException?.Message}");
                }
            }
        }

        void Collect(JsonNode node, string path = "")
        {
            var children = node is JsonObject o ? o.Select(p => (p.Key, p.Value)) : node is JsonArray a ? a.Select((n, i) => (Key: $"{i}", Value: n)) : [];
            foreach (var (key, value) in children)
            {
                paths.Add($"{path}/{key}");
                Collect(value!, $"{path}/{key}");
            }
        }

        static (JsonNode Parent, string Name) Find(JsonNode root, string path)
        {
            var steps = path[1..].Split('/');
            return (steps[..^1].Aggregate(root, (node, step) => node is JsonArray a ? a[int.Parse(step, System.Globalization.CultureInfo.InvariantCulture)]! : node[step]!), steps[^1]);
        }
    }
}
