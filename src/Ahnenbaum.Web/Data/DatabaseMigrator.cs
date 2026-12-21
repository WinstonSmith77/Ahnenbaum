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
        db.Database.Migrate();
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
