using Ahnenbaum.Web.Data;
using Microsoft.Data.Sqlite;

namespace Ahnenbaum.Tests;

public sealed class DatabaseFileTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-file-").FullName;
    private readonly string path;
    private readonly string oldPath;

    public DatabaseFileTests()
    {
        path = Path.Combine(directory, DatabaseFile.Name);
        oldPath = Path.Combine(directory, DatabaseFile.OldName);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static SqliteConnection Open(string file)
    {
        var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        connection.Open();
        return connection;
    }

    private static object? Sql(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void Create(string file, string value)
    {
        using var connection = Open(file);
        Sql(connection, $"PRAGMA journal_mode = 'wal'; CREATE TABLE T (V TEXT); INSERT INTO T VALUES ('{value}')");
    }

    private static object? Value(string file)
    {
        using var connection = Open(file);
        return Sql(connection, "SELECT V FROM T");
    }

    [Fact]
    public void Renames_the_old_file_and_keeps_its_data()
    {
        Create(oldPath, "kept");

        Assert.True(DatabaseFile.AdoptOldExtension(path));

        Assert.Equal([path], Directory.GetFiles(directory));
        Assert.Equal("kept", Value(path));
        using var connection = Open(path);
        Assert.Equal("wal", Sql(connection, "PRAGMA journal_mode"));
    }

    [Fact]
    public void Includes_changes_that_a_crash_left_in_the_wal_file()
    {
        var running = Path.Combine(directory, "running.db");
        using (var connection = Open(running))
        {
            Sql(connection, "PRAGMA journal_mode = 'wal'; CREATE TABLE T (V TEXT); INSERT INTO T VALUES ('from the wal')");
            File.Copy(running, oldPath);
            File.Copy(running + "-wal", oldPath + "-wal");
        }

        Assert.True(DatabaseFile.AdoptOldExtension(path));

        Assert.Equal("from the wal", Value(path));
        Assert.False(File.Exists(oldPath + "-wal"));
    }

    [Fact]
    public void Never_replaces_a_file_with_the_new_name()
    {
        Create(oldPath, "old");
        Create(path, "new");

        Assert.False(DatabaseFile.AdoptOldExtension(path));

        Assert.Equal("new", Value(path));
        Assert.Equal("old", Value(oldPath));
    }

    [Fact]
    public void Leaves_a_file_alone_that_is_still_open()
    {
        Create(oldPath, "in use");
        using var other = Open(oldPath);
        Sql(other, "SELECT V FROM T");

        Assert.ThrowsAny<Exception>(() => DatabaseFile.AdoptOldExtension(path));

        Assert.False(File.Exists(path));
        Assert.Equal("in use", Value(oldPath));
    }

    [Fact]
    public void Does_nothing_for_new_databases_and_other_extensions()
    {
        Assert.False(DatabaseFile.AdoptOldExtension(path));
        Create(oldPath, "own path");
        Assert.False(DatabaseFile.AdoptOldExtension(oldPath));
        Assert.True(File.Exists(oldPath));
    }
}
