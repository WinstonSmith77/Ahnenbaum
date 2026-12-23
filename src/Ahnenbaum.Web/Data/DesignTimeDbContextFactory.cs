using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ahnenbaum.Web.Data;

/// <summary>Lets `dotnet ef` create the context without starting the web app.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<FamilyTreeDbContext>
{
    public FamilyTreeDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite("Data Source=design-time.abdb").Options);
}
