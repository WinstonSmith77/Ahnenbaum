using Ahnenbaum.Web;
using Ahnenbaum.Web.Components;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;

var desktopSettings = new ConfigurationBuilder().AddCommandLine(args).Build();
using var desktop = DesktopApp.IsEnabled ? new DesktopFolder(desktopSettings["Desktop:Folder"] ?? DesktopFolder.DefaultPath) : null;
if (desktop is not null)
{
    AppDomain.CurrentDomain.UnhandledException += (_, e) => desktop.ReportFailure(e.ExceptionObject);
    if (!desktop.IsFirst)
    {
        if (await desktop.ReadUrlAsync(TimeSpan.FromSeconds(30)) is { } url)
        {
            DesktopApp.TellAddress(url);
        }

        return;
    }
}

// Electron may start the desktop version in any folder, but its styles and scripts are next to it.
var builder = WebApplication.CreateBuilder(desktop is null
    ? new WebApplicationOptions { Args = args }
    : new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory, EnvironmentName = Environments.Production });
if (desktop is not null)
{
    // Any free port, reachable only from this computer.
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Services.AddSingleton(desktop);
    builder.Services.AddHostedService<DesktopApp>();
}

builder.Services.AddLocalization(o => o.ResourcesPath = "Resources");
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// By default the database lives in the user's home folder: ~/ahnenbaum/ahnenbaum.abdb.
var dbPath = builder.Configuration["Database:Path"]
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ahnenbaum", DatabaseFile.Name);
dbPath = Path.Combine(builder.Environment.ContentRootPath, dbPath);
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
DatabaseFile.AdoptOldExtension(dbPath);
builder.Services.AddDbContextFactory<FamilyTreeDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
builder.Services.AddSingleton<ChangeHistory>();
builder.Services.AddSingleton<PhotoDateCache>();
builder.Services.AddHttpClient(nameof(PlaceFinder), c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton(s => new PlaceFinder(
    s.GetRequiredService<IDbContextFactory<FamilyTreeDbContext>>(),
    s.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(PlaceFinder)),
    builder.Configuration["Map:SearchUrl"]));
builder.Services.AddScoped<PersonService>();
builder.Services.AddScoped<GroupService>();
builder.Services.AddScoped<JsonDumpService>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddScoped<FamilyViewOptions>();
builder.Services.AddScoped<UiStyle>();
builder.Services.AddScoped<LastView>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    using var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FamilyTreeDbContext>>().CreateDbContext();
    var converted = DatabaseMigrator.Migrate(db);
    if (converted > 0)
    {
        app.Logger.LogInformation("Converted {Count} dates to the stored date format.", converted);
    }

    try
    {
        DatabaseDescription.WriteNextTo(dbPath);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        // Only a help for other programs: the app works without it.
        app.Logger.LogWarning(e, "The description of the database could not be written.");
    }

    // Photos replaced or deleted in the last session, kept until now for undo.
    var unused = PhotoFiles.DeleteUnused(dbPath);
    if (unused > 0)
    {
        app.Logger.LogInformation("Deleted {Count} photo files that are no longer used.", unused);
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
// The language comes from the cookie set by the picker, else from the browser, else English.
app.UseRequestLocalization(new RequestLocalizationOptions()
    .SetDefaultCulture(Localization.Cultures[0])
    .AddSupportedCultures(Localization.Cultures)
    .AddSupportedUICultures(Localization.Cultures));

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.MapStaticAssets();
// A photo by its id. Pages add "?v=<time it was added>" (PhotoInfo.Url), so another picture under the same id gets a new address.
app.MapGet("/photos/{photoId:int}", async (int photoId, PersonService people, HttpContext context) => Photo(await people.GetPhotoAsync(photoId), context));
app.MapGet("/photos/marriage/{photoId:int}", async (int photoId, PersonService people, HttpContext context) => Photo(await people.GetMarriagePhotoAsync(photoId), context));

static IResult Photo(PhotoContent? photo, HttpContext context)
{
    if (photo is null)
    {
        return Results.NotFound();
    }

    context.Response.Headers.CacheControl = "private, max-age=31536000";
    return Results.File(photo.Data, "image/jpeg", lastModified: DateTime.SpecifyKind(photo.UpdatedAt, DateTimeKind.Utc));
}

app.MapGet("/export/gedcom", async (PersonService people) => Results.File(
    GedcomExporter.ExportFile(await people.GetAllAsync(), await people.GetAllMarriagesAsync()),
    "application/x-gedcom",
    $"ahnenbaum-{DateTime.Now:yyyy-MM-dd}.ged"));
// All data with photos, for backups or moving to another computer; imported again on the page /import.
app.MapGet("/export/json", async (JsonDumpService dump) => Results.File(
    await dump.ExportAsync(),
    "application/json",
    $"ahnenbaum-{DateTime.Now:yyyy-MM-dd}.json"));
// The database itself with its photos as a zip file; restored again on the page /restore.
app.MapGet("/export/database", async (BackupService backup) => Results.File(
    await backup.CreateZipAsync(),
    "application/zip",
    $"ahnenbaum-{DateTime.Now:yyyy-MM-dd}.zip"));
// Called by the language picker; the page is then reloaded in the new language.
app.MapGet("/culture/set", (string culture, string? redirectUri, HttpContext context) =>
{
    if (Localization.Cultures.Contains(culture))
    {
        context.Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
            new CookieOptions { MaxAge = TimeSpan.FromDays(365), IsEssential = true, SameSite = SameSiteMode.Lax });
    }
    return Results.LocalRedirect(RedirectHttpResult.IsLocalUrl(redirectUri) ? redirectUri : "/");
});
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
