using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Tests;

/// <summary>
/// Opens the database file at <paramref name="path"/> as the app does, but without keeping connections, so that the file can be deleted after a test.
/// <paramref name="timeout"/>: how many seconds to wait while another connection writes.
/// </summary>
internal sealed class TestFactory(string path, int timeout = 30) : IDbContextFactory<FamilyTreeDbContext>
{
    private readonly DbContextOptions<FamilyTreeDbContext> options =
        new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite($"Data Source={path};Pooling=False;Default Timeout={timeout}").Options;

    /// <summary>The same, after creating the file or bringing it to the current format.</summary>
    public static TestFactory Migrated(string path)
    {
        var factory = new TestFactory(path);
        using var db = factory.CreateDbContext();
        DatabaseMigrator.Migrate(db);
        return factory;
    }

    public FamilyTreeDbContext CreateDbContext() => new(options);
}
