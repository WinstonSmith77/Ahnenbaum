using System.IO.Compression;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Ahnenbaum.Tests;

public sealed class BackupServiceTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ahnenbaum-backup-").FullName;
    private readonly string oneDrive;
    private readonly Factory factory;

    public BackupServiceTests()
    {
        oneDrive = Path.Combine(directory, "OneDrive");
        factory = Open(Path.Combine(directory, "source.db"));
        using var db = factory.CreateDbContext();
        DatabaseMigrator.Migrate(db);
        Add("Max");
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static Factory Open(string path) => new(new DbContextOptionsBuilder<FamilyTreeDbContext>()
        .UseSqlite($"Data Source={path};Pooling=False").Options);

    private void Add(string firstName)
    {
        using var db = factory.CreateDbContext();
        db.People.Add(new Person { FirstName = firstName });
        db.SaveChanges();
    }

    private BackupService Service() => new(factory, new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Backup:OneDrivePath"] = oneDrive }).Build());

    private List<string> NamesIn(Stream zip)
    {
        using var archive = new ZipArchive(zip);
        var entry = Assert.Single(archive.Entries);
        Assert.Equal("ahnenbaum.db", entry.Name);
        var path = Path.Combine(directory, $"{Guid.NewGuid()}.db");
        entry.ExtractToFile(path);
        using var db = Open(path).CreateDbContext();
        return db.People.OrderBy(p => p.Id).Select(p => p.FirstName).ToList();
    }

    [Fact]
    public async Task The_zip_holds_a_working_copy_of_the_database() =>
        Assert.Equal(["Max"], NamesIn(new MemoryStream(await Service().CreateZipAsync())));

    [Fact]
    public async Task Replaces_the_last_copy_in_OneDrive()
    {
        Directory.CreateDirectory(oneDrive);
        var path = await Service().CopyToOneDriveAsync();
        Assert.Equal(Path.Combine(oneDrive, "ahnenbaum.zip"), path);

        Add("Ann");
        await Service().CopyToOneDriveAsync();

        Assert.Equal([path], Directory.GetFiles(oneDrive));
        using var file = File.OpenRead(path!);
        Assert.Equal(["Max", "Ann"], NamesIn(file));
    }

    [Fact]
    public async Task Without_a_OneDrive_folder_nothing_is_copied()
    {
        Assert.Null(await Service().CopyToOneDriveAsync());
        Assert.False(Directory.Exists(oneDrive));
    }

    private sealed class Factory(DbContextOptions<FamilyTreeDbContext> options) : IDbContextFactory<FamilyTreeDbContext>
    {
        public FamilyTreeDbContext CreateDbContext() => new(options);
    }
}
