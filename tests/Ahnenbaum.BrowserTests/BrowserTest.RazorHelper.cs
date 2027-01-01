using Microsoft.Playwright;

namespace Ahnenbaum.BrowserTests;

public sealed partial class BrowserTest
{
    private async Task RazorHelperAsync()
    {
        // The app of this group runs without the setting.
        await GoAsync("");
        var link = page.GetByRole(AriaRole.Link, new() { Name = "Family tree", Exact = true });
        await link.HoverAsync();
        await CheckAsync(async () => (await link.GetAttributeAsync("title"))?.Contains(".razor", StringComparison.Ordinal) == false, "tooltips name no .razor file without 'razorHelper'");

        await using var app = await TestApp.StartAsync(razorHelper: true);
        var other = await page.Context.NewPageAsync();
        await other.GotoAsync(app.Url.ToString());
        await CheckAsync(async () => await other.Locator(".header .razor-helper").IsVisibleAsync() && await page.Locator(".header .razor-helper").CountAsync() == 0,
            "the title bar says that it is on, and only then");
        var import = other.Locator(".header a[href='import']");
        await other.Locator(".header .menu summary", new() { HasText = "Import / Export" }).ClickAsync();
        await import.HoverAsync();
        await CheckAsync(async () => await import.GetAttributeAsync("title") is { } title && title.EndsWith("\nImportExportMenu.razor", StringComparison.Ordinal)
            && title.Length > "\nImportExportMenu.razor".Length, "with it, a tooltip also names the .razor file, below its own text");
        var heading = other.Locator("h1");
        await heading.HoverAsync();
        await CheckAsync(async () => (await heading.GetAttributeAsync("title"))?.EndsWith(".razor", StringComparison.Ordinal) == true, "and elements without a tooltip get one");
        await CheckAsync(async () => (await import.GetAttributeAsync("title"))?.Contains(".razor", StringComparison.Ordinal) == false, "which is gone once the mouse has left");
        Check(app.Errors().Count == 0, "and the app logged no error");
        await other.CloseAsync();
    }
}
