using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ahnenbaum.Web.Data;

/// <summary>Brings a database up to the current schema, including databases from before migrations existed.</summary>
public static class DatabaseMigrator
{
    public static void Migrate(FamilyTreeDbContext db)
    {
        AdoptDatabaseWithoutHistory(db);
        BackUpBeforeMigrating(db);
        db.Database.Migrate();
    }

    /// <summary>
    /// Copies an existing database file before new migrations change it, e.g. "ahnenbaum.before-AddLastNames.db".
    /// Migrations that rebuild tables in SQLite cannot run in a single transaction, so this is the way back.
    /// </summary>
    private static void BackUpBeforeMigrating(FamilyTreeDbContext db)
    {
        var pending = db.Database.GetPendingMigrations().ToList();
        if (pending.Count == 0 || db.Database.GetAppliedMigrations().FirstOrDefault() is null)
            return;

        var path = new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
        if (string.IsNullOrEmpty(path) || path == ":memory:" || !File.Exists(path))
            return;

        var name = pending[^1][(pending[^1].IndexOf('_') + 1)..];
        var backup = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,
            $"{Path.GetFileNameWithoutExtension(path)}.before-{name}{Path.GetExtension(path)}");
        if (File.Exists(backup))
            return;

        using var source = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        using var target = new SqliteConnection($"Data Source={backup};Pooling=False");
        source.Open();
        source.BackupDatabase(target);
    }

    /// <summary>
    /// Early versions created the database with EnsureCreated, which records no migrations.
    /// Such a database is marked as having the migrations its tables already match,
    /// so that Migrate only adds what is missing instead of failing on existing tables.
    /// </summary>
    private static void AdoptDatabaseWithoutHistory(FamilyTreeDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var wasClosed = connection.State != System.Data.ConnectionState.Open;
        if (wasClosed)
            connection.Open();
        try
        {
            var history = db.GetService<IHistoryRepository>();
            if (history.Exists() || !TableExists("People"))
                return;

            var migrations = db.Database.GetMigrations().ToList();
            var applied = new List<string> { migrations.Single(m => m.EndsWith("_InitialCreate")) };
            if (TableExists("Marriages"))
                applied.Add(migrations.Single(m => m.EndsWith("_AddMarriages")));

            var version = ProductInfo.GetVersion();
            using var transaction = connection.BeginTransaction();
            Execute(history.GetCreateScript());
            foreach (var id in applied)
                Execute(history.GetInsertScript(new HistoryRow(id, version)));
            transaction.Commit();

            void Execute(string sql)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
        }
        finally
        {
            if (wasClosed)
                connection.Close();
        }

        bool TableExists(string name)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "$name";
            parameter.Value = name;
            command.Parameters.Add(parameter);
            return Convert.ToInt32(command.ExecuteScalar()) > 0;
        }
    }
}
