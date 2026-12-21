using Ahnenbaum.Web.Components;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// By default the database lives in App_Data/ahnenbaum.db next to the project.
var dbPath = builder.Configuration["Database:Path"] ?? "App_Data/ahnenbaum.db";
dbPath = Path.Combine(builder.Environment.ContentRootPath, dbPath);
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
builder.Services.AddDbContextFactory<FamilyTreeDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
builder.Services.AddScoped<PersonService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    using var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FamilyTreeDbContext>>().CreateDbContext();
    DatabaseMigrator.Migrate(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.MapStaticAssets();
app.MapGet("/export/gedcom", async (PersonService people) => Results.File(
    GedcomExporter.ExportFile(await people.GetAllAsync(), await people.GetAllMarriagesAsync()),
    "application/x-gedcom",
    $"ahnenbaum-{DateTime.Now:yyyy-MM-dd}.ged"));
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
