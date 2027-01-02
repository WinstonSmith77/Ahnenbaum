using Ahnenbaum.Web;
using Ahnenbaum.Web.Components;
using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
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
    .AddInteractiveServerComponents()
    // By default a message of more than 32 KB ends the connection, and with it the form in which long notes were typed.
    .AddHubOptions(o => o.MaximumReceiveMessageSize = Person.MaxMessageBytes);

// By default the database lives in the user's home folder: ~/Ahnenbaum/ahnenbaum.abdb.
var dbPath = builder.Configuration["Database:Path"]
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Ahnenbaum", DatabaseFile.Name);
dbPath = Path.Combine(builder.Environment.ContentRootPath, dbPath);
// Looked at before anything is created there.
builder.Services.AddSingleton(FirstStart.Of(Path.GetDirectoryName(dbPath)!));
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
DatabaseFile.AdoptOldExtension(dbPath);
builder.Services.AddDbContextFactory<FamilyTreeDbContext>(o => o.UseSqlite(DatabaseFile.ConnectionString(dbPath, pooling: true)));
builder.Services.AddSingleton<ChangeHistory>();
builder.Services.AddSingleton<PhotoDateCache>();
builder.Services.AddSingleton<SmallPhotos>();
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
builder.Services.AddScoped<PendingInput>();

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

    // Also the names from before the renaming, so that the files left over by it are known as the app's.
    var namesBefore = PhotoFiles.NamesUsedBy(dbPath);
    var named = await PhotoNames.ApplyAsync(db);
    if (named > 0)
    {
        app.Logger.LogInformation("Named {Count} photo files after their people.", named);
    }

    // Photos replaced or deleted in the last session, kept until now for undo.
    var unused = PhotoFiles.DeleteUnused(dbPath, [.. namesBefore, .. await PhotoNames.AllAsync(db)]);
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
app.MapPhotos();
app.MapExports();
app.MapGuide();
app.MapLanguagePicker();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
