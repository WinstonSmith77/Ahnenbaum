using Ahnenbaum.Web.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Localization;

namespace Ahnenbaum.Web;

/// <summary>What the app answers besides its pages: photos, exported files, the guide and the choice of the language.</summary>
public static class Endpoints
{
    public static void MapPhotos(this WebApplication app)
    {
        // A photo by its id. Pages add "?v=<time it was added>" (PhotoInfo.Url), so another picture under the same id gets a new address.
        // With "&small=true" (PhotoInfo.SmallUrl) it is made smaller.
        app.MapGet("/photos/{photoId:int}", async (int photoId, bool? small, PersonService people, HttpContext context) => Photo(await people.GetPhotoAsync(photoId, small ?? false), context));
        app.MapGet("/photos/marriage/{photoId:int}", async (int photoId, bool? small, PersonService people, HttpContext context) => Photo(await people.GetMarriagePhotoAsync(photoId, small ?? false), context));
    }

    private static IResult Photo(PhotoContent? photo, HttpContext context)
    {
        if (photo is null)
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = "private, max-age=31536000";
        return Results.File(photo.Data, "image/jpeg", lastModified: DateTime.SpecifyKind(photo.UpdatedAt, DateTimeKind.Utc));
    }

    public static void MapExports(this WebApplication app)
    {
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
    }

    /// <summary>The guide for users in each language. The desktop version opens the files themselves instead.</summary>
    public static void MapGuide(this WebApplication app)
    {
        foreach (var file in Localization.Guides.Values)
        {
            app.MapGet($"/{file}", () => Results.File(Path.Combine(AppContext.BaseDirectory, file), "application/pdf"));
        }
    }

    public static void MapLanguagePicker(this WebApplication app)
    {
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
    }
}
