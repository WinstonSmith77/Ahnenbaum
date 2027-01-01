using System.Globalization;
using System.Text.RegularExpressions;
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
        var box = other.Locator(".razor-name");
        var name = await box.InnerTextAsync();
        Check(ElementName().IsMatch(name) && name.StartsWith("ImportExportMenu:", StringComparison.Ordinal) && await import.GetAttributeAsync("title") is { Length: 0 },
            $"with it, only the unique name of the element shows ({name})");
        await other.Locator("h1").HoverAsync();
        await CheckAsync(async () => !string.IsNullOrEmpty(await import.GetAttributeAsync("title")), "and its own tooltip is back once the mouse has left");

        // Also dropdowns and checkboxes, which are disabled while nobody is selected in the tree.
        var helped = new BrowserTest(other, app.Url, app.Directory);
        var anna = await helped.NewPersonAsync("Anna", "Female");
        var names = new HashSet<string>();
        foreach (var (address, state) in new[] { ("family", "disabled"), ($"family/{anna}", "enabled") })
        {
            await helped.GoAsync(address);
            foreach (var label in new[] { "Which people are shown", "In-laws", "Relationship" })
            {
                var control = other.GetByLabel(label, new() { Exact = true });
                await control.HoverAsync(new() { Force = true });
                var title = await box.InnerTextAsync();
                Check(ElementName().IsMatch(title) && title.StartsWith("Family:", StringComparison.Ordinal),
                    $"the tooltip of the {state} '{label}' names it ({title})");
                names.Add(title);
            }
        }

        Check(names.Count == 3, "each of them has a name of its own");

        // Drawings have tooltips too, such as the rings of a marriage.
        var ben = await helped.NewPersonAsync("Ben", "Male");
        await helped.GoAsync($"person/{ben}/edit");
        await other.Locator("select[aria-label='+ Add spouse…']").SelectOptionAsync(anna.ToString(CultureInfo.InvariantCulture));
        await helped.SettleAsync();
        await helped.SaveAsync(ben);
        await helped.GoAsync($"family/{anna}");
        var ring = other.Locator(".rings .ring");
        await ring.HoverAsync(new() { Force = true });
        var ringName = await box.InnerTextAsync();
        Check(ElementName().IsMatch(ringName) && ringName.StartsWith("Family:", StringComparison.Ordinal), $"also the drawn rings have a name ({ringName})");

        Check(app.Errors().Count == 0, "and the app logged no error");
        await other.CloseAsync();
    }

    [GeneratedRegex(@"^\w+:\d+(\.\d+)?$")]
    private static partial Regex ElementName();
}
