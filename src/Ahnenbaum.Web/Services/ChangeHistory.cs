using System.Data.Common;
using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Ahnenbaum.Web.Services;

/// <summary>What a change did: a UI text such as "Edit {0}" and the name to put in.</summary>
public record ChangeInfo(string Text, string Name);

/// <summary>
/// Remembers the saved changes for undo and redo, shared by all tabs and kept until the app is closed.
/// A change is everything one press of a button wrote, found by comparing the tables before and after it;
/// undoing puts exactly those rows back, with their ids.
/// </summary>
public sealed class ChangeHistory(IDbContextFactory<FamilyTreeDbContext> dbFactory) : IDisposable
{
    public const string AddPerson = "Add {0}";
    public const string EditPerson = "Edit {0}";
    public const string DeletePerson = "Delete {0}";
    public const string AddMarriage = "Add the marriage of {0}";
    public const string EditMarriage = "Edit the marriage of {0}";
    public const string RemoveMarriage = "Remove the marriage of {0}";
    public const string AddGroup = "Add the group {0}";
    public const string EditGroup = "Edit the group {0}";
    public const string DeleteGroup = "Delete the group {0}";
    public const string MovePlace = "Move {0} on the map";
    public const string Outdated = "This is no longer possible, as the data was changed in another way.";

    /// <summary>All texts used here, for the check of the translations.</summary>
    public static IReadOnlyList<string> TextKeys { get; } =
        [AddPerson, EditPerson, DeletePerson, AddMarriage, EditMarriage, RemoveMarriage, AddGroup, EditGroup, DeleteGroup, MovePlace, Outdated];

    /// <summary>How many changes are kept.</summary>
    public const int MaxChanges = 50;

    private const string PlacePositions = "PlacePositions";

    // In the order in which rows can be written: names before people, people before what belongs to them.
    // A photo row only names its file, which stays until the next start (see PhotoFiles), so undo can point back to it.
    private static readonly (string Name, string Key)[] Tables =
        [("LastNames", "Id"), ("People", "Id"), ("Groups", "Id"), ("GroupMembers", "Id"), ("Nicknames", "Id"),
         ("Marriages", "Id"), ("Photos", "Id"), ("MarriagePhotos", "Id"), (PlacePositions, "Id")];

    /// <summary>A row before and after a change; null where it did not exist.</summary>
    private sealed record RowChange(string Table, long Key, Row? Before, Row? After);

    private sealed record Row(string[] Columns, object[] Values)
    {
        public bool SameAs(Row? other) => other is not null && Columns.SequenceEqual(other.Columns) &&
            Values.Zip(other.Values).All(v => v.First is byte[] a && v.Second is byte[] b ? a.AsSpan().SequenceEqual(b) : Equals(v.First, v.Second));
    }

    private sealed record Change(ChangeInfo Info, List<RowChange> Rows);

    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly List<Change> undo = [];
    private readonly List<Change> redo = [];

    /// <summary>The change that undo would take back, or null.</summary>
    public ChangeInfo? NextUndo { get; private set; }

    /// <summary>The change that redo would make again, or null.</summary>
    public ChangeInfo? NextRedo { get; private set; }

    /// <summary>Raised on any thread when <see cref="NextUndo"/> or <see cref="NextRedo"/> changed.</summary>
    public event Action? Changed;

    public void Dispose() => gate.Dispose();

    /// <summary>
    /// Runs <paramref name="action"/> and remembers what it wrote as one change, even if it stopped halfway.
    /// <paramref name="text"/> is one of the texts above, and <paramref name="name"/> gives the name for it, called after the action.
    /// </summary>
    public async Task RecordAsync(string text, Func<Task<string>> name, Func<Task> action)
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            var before = await ReadAllAsync(db);
            try
            {
                await action();
            }
            finally
            {
                await RememberAsync(db, before, text, name);
            }
        }
        finally
        {
            gate.Release();
            // Also after an exception, as what was written until then can be undone.
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Like <see cref="RecordAsync"/>, but all or nothing: if <paramref name="action"/> returns false or throws, what it wrote until then is taken back.
    /// </summary>
    public async Task RecordOrRevertAsync(string text, Func<Task<string>> name, Func<Task<bool>> action)
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            var before = await ReadAllAsync(db);
            var done = false;
            try
            {
                done = await action();
            }
            finally
            {
                // Should taking it back not be possible, it can at least be undone.
                if (done || !await ApplyAsync(Compare(before, await ReadAllAsync(db)), back: true))
                {
                    await RememberAsync(db, before, text, name);
                }
            }
        }
        finally
        {
            gate.Release();
            Changed?.Invoke();
        }
    }

    /// <summary>Takes the last change back. Returns an error message, or null on success.</summary>
    public Task<string?> UndoAsync() => MoveAsync(undo, redo, back: true);

    /// <summary>Makes the change taken back last again. Returns an error message, or null on success.</summary>
    public Task<string?> RedoAsync() => MoveAsync(redo, undo, back: false);

    /// <summary>
    /// Runs <paramref name="action"/>, which replaces all data (an import or a restore), while nothing else is saved, and then forgets everything.
    /// If it returns false or throws, nothing was replaced and the changes are kept.
    /// </summary>
    public async Task ReplaceAllAsync(Func<Task<bool>> action)
    {
        await gate.WaitAsync();
        try
        {
            if (await action())
            {
                Forget();
            }
        }
        finally
        {
            gate.Release();
        }

        Changed?.Invoke();
    }

    private void Forget()
    {
        undo.Clear();
        redo.Clear();
        Update();
    }

    private void Update()
    {
        NextUndo = undo.LastOrDefault()?.Info;
        NextRedo = redo.LastOrDefault()?.Info;
    }

    /// <summary>The rows that differ, without newly found places.</summary>
    private static List<RowChange> Compare(Dictionary<(string, long), Row> before, Dictionary<(string, long), Row> after)
    {
        var rows = new List<RowChange>();
        foreach (var (table, key) in before.Keys.Union(after.Keys))
        {
            var old = before.GetValueOrDefault((table, key));
            var now = after.GetValueOrDefault((table, key));
            if (old is null ? now is null : old.SameAs(now))
            {
                continue;
            }

            // Looked up by a map open in another tab while this was saved: not part of the change, and looked up again it would keep redo from writing it.
            if (table == PlacePositions && old is null)
            {
                continue;
            }

            rows.Add(new RowChange(table, key, old, now));
        }

        return rows;
    }

    private async Task RememberAsync(FamilyTreeDbContext db, Dictionary<(string, long), Row> before, string text, Func<Task<string>> name)
    {
        var rows = Compare(before, await ReadAllAsync(db));
        if (rows.Count == 0)
        {
            return;
        }

        undo.Add(new Change(new ChangeInfo(text, await name()), rows));
        if (undo.Count > MaxChanges)
        {
            undo.RemoveAt(0);
        }

        redo.Clear();
        Update();
    }

    private async Task<string?> MoveAsync(List<Change> from, List<Change> to, bool back)
    {
        string? error = null;
        await gate.WaitAsync();
        try
        {
            if (from.LastOrDefault() is not { } change)
            {
                return null;
            }

            if (await ApplyAsync(change.Rows, back))
            {
                from.RemoveAt(from.Count - 1);
                to.Add(change);
                Update();
            }
            else
            {
                Forget();
                error = Outdated;
            }
        }
        finally
        {
            gate.Release();
        }

        Changed?.Invoke();
        return error;
    }

    /// <summary>Writes the rows as they were before (or after) the change. Returns false if they are not as the change left them.</summary>
    private async Task<bool> ApplyAsync(List<RowChange> rows, bool back)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        foreach (var row in rows)
        {
            var current = await ReadRowAsync(db, row.Table, row.Key);
            var expected = back ? row.After : row.Before;
            if (expected is null ? current is not null : !expected.SameAs(current))
            {
                return false;
            }
        }

        // People may refer to parents that are written after them.
        await ExecuteAsync(db, "PRAGMA defer_foreign_keys = ON");
        foreach (var (table, key) in Tables)
        {
            foreach (var row in rows.Where(r => r.Table == table))
            {
                if ((back ? row.Before : row.After) is { } target)
                {
                    await WriteRowAsync(db, table, key, target);
                }
            }
        }

        // Deleted last and in reverse, when nothing refers to these rows any more.
        foreach (var (table, key) in Tables.Reverse())
        {
            foreach (var row in rows.Where(r => r.Table == table && (back ? r.Before : r.After) is null))
            {
                await ExecuteAsync(db, $"DELETE FROM \"{table}\" WHERE \"{key}\" = $p0", row.Key);
            }
        }

        await transaction.CommitAsync();
        return true;
    }

    /// <summary>All rows by table and key.</summary>
    private static async Task<Dictionary<(string, long), Row>> ReadAllAsync(FamilyTreeDbContext db)
    {
        var result = new Dictionary<(string, long), Row>();
        foreach (var (table, key) in Tables)
        {
            foreach (var row in await QueryAsync(db, $"SELECT * FROM \"{table}\""))
            {
                result[(table, (long)row.Values[Array.IndexOf(row.Columns, key)])] = row;
            }
        }

        return result;
    }

    private static async Task<Row?> ReadRowAsync(FamilyTreeDbContext db, string table, long id)
    {
        var key = Tables.First(t => t.Name == table).Key;
        return (await QueryAsync(db, $"SELECT * FROM \"{table}\" WHERE \"{key}\" = $p0", id)).SingleOrDefault();
    }

    /// <summary>Adds or updates a row. Not "INSERT OR REPLACE": that deletes the old row and with it what refers to it.</summary>
    private static Task WriteRowAsync(FamilyTreeDbContext db, string table, string key, Row row)
    {
        var columns = string.Join(", ", row.Columns.Select(c => $"\"{c}\""));
        var values = string.Join(", ", row.Columns.Select((_, i) => $"$p{i}"));
        var updates = string.Join(", ", row.Columns.Where(c => c != key).Select(c => $"\"{c}\" = excluded.\"{c}\""));
        return ExecuteAsync(db, $"INSERT INTO \"{table}\" ({columns}) VALUES ({values}) ON CONFLICT (\"{key}\") DO UPDATE SET {updates}", row.Values);
    }

    private static async Task<List<Row>> QueryAsync(FamilyTreeDbContext db, string sql, params object[] values)
    {
        await using var command = await CommandAsync(db, sql, values);
        await using var reader = await command.ExecuteReaderAsync();
        var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
        var rows = new List<Row>();
        while (await reader.ReadAsync())
        {
            var row = new object[columns.Length];
            reader.GetValues(row);
            rows.Add(new Row(columns, row));
        }

        return rows;
    }

    private static async Task ExecuteAsync(FamilyTreeDbContext db, string sql, params object[] values)
    {
        await using var command = await CommandAsync(db, sql, values);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<DbCommand> CommandAsync(FamilyTreeDbContext db, string sql, object[] values)
    {
        // Closed again together with the context.
        await db.Database.OpenConnectionAsync();
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
#pragma warning disable CA2100 // Built only from the table and column names of our own database; values are parameters.
        command.CommandText = sql;
#pragma warning restore CA2100
        for (var i = 0; i < values.Length; i++)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = $"$p{i}";
            parameter.Value = values[i];
            command.Parameters.Add(parameter);
        }

        return command;
    }
}
