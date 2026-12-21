using Ahnenbaum.Web.Components;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Die Datenbank liegt standardmäßig in App_Data/ahnenbaum.db neben dem Projekt.
var dbPfad = builder.Configuration["Datenbank:Pfad"] ?? "App_Data/ahnenbaum.db";
dbPfad = Path.Combine(builder.Environment.ContentRootPath, dbPfad);
Directory.CreateDirectory(Path.GetDirectoryName(dbPfad)!);
builder.Services.AddDbContextFactory<AhnenbaumDbContext>(o => o.UseSqlite($"Data Source={dbPfad}"));
builder.Services.AddScoped<PersonService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AhnenbaumDbContext>>().CreateDbContext();
    db.Database.EnsureCreated();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
