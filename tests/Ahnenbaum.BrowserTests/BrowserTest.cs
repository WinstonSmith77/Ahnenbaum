using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Ahnenbaum.BrowserTests;

/// <summary>
/// Checks in a real browser what the unit tests cannot see: JavaScript, focus and what Blazor sends when.
/// The people are made up. confirm() is replaced, so that no dialog ever opens: it answers <c>window.__answer</c>
/// and counts its calls in <c>window.__asked</c>. The dialog for saving a file is replaced too: what is "saved" lands in <c>window.__saved</c>.
/// </summary>
public sealed partial class BrowserTest(IPage page, Uri baseUrl, string directory)
{
    /// <summary>At most one group for each processor at a time: on a small computer, such as those of GitHub, they would run into their timeouts.</summary>
    private static readonly SemaphoreSlim Slots = new(Math.Max(2, Environment.ProcessorCount));

    private static string? onlyGroups;

    private readonly StringBuilder output = new();

    /// <summary>Since the last check, so that each one is printed with the time of its own steps.</summary>
    private readonly Stopwatch sinceLastCheck = Stopwatch.StartNew();

    /// <summary>Parts of the errors that the checks cause on purpose. Any other error in the log of the app or in the browser fails the group.</summary>
    private readonly List<string> expectedErrors = [];
    private int checks;
    private int failures;

    /// <summary>
    /// Runs the groups at the same time, each with an app and a database of its own. Within a group the order matters:
    /// Escape needs the marriage of the spouse check, and the imported files have the father and the nickname in them.
    /// The longest groups come first, so that none of them is left to run alone at the end.
    /// </summary>
    /// <param name="only">Part of the name of the groups to run, to try out a change quickly; all without it.</param>
    public static async Task<int> RunAsync(string? only = null)
    {
        onlyGroups = only;
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "chrome", Headless = true });
        var results = await Task.WhenAll(
            RunGroupAsync(browser, "Spouse and Escape", async (test, anna, ben) =>
            {
                await test.OneSpouseAsync(anna, ben);
                await test.EscapeAsync(ben);
                await test.CardsAsync(anna, ben);
                await test.MarriagePhotoAsync(anna, ben);
                await test.InlineMarriageAsync(anna, ben);
            }),
            RunGroupAsync(browser, "Language, list, zoom, undo and deletion", async (test, anna, ben) =>
            {
                await test.LanguageAsync(ben);
                await test.SearchAsync(anna, ben);
                await test.TreeToolsAsync(anna, ben);
                await test.DeleteAndUndoAsync(anna, ben);
                await test.NoSuchPageAsync();
            }),
            RunGroupAsync(browser, "Tabs and photos", async (test, _, ben) =>
            {
                await test.TabsAsync(ben);
                await test.PhotoAsync(ben);
                await test.PhotoDropAsync(ben);
                await test.LargePhotoAsync(ben);
            }),
            RunGroupAsync(browser, "Parents, nicknames and import", async (test, anna, ben) =>
            {
                await test.NewParentAsync(ben);
                await test.NicknameAsync(anna, ben);
                await test.ImportFilesAsync();
            }),
            RunGroupAsync(browser, "Nothing lost on Save", (test, anna, ben) => test.NothingLostAsync(anna, ben)),
            RunGroupAsync(browser, "Styles and certainty", async (test, _, ben) =>
            {
                await test.StyleAsync(ben);
                await test.CertaintyAsync(ben);
            }),
            RunGroupAsync(browser, "First start", (test, _, _) => test.FirstStartAsync()),
            RunGroupAsync(browser, "Who is shown in the tree", async (test, _, ben) =>
            {
                // Both need the father.
                await test.NewParentAsync(ben);
                await test.FamilyPartAsync(ben);
                await test.NobodySelectedAsync(ben);
            }),
            RunGroupAsync(browser, "Razor helper", (test, _, _) => test.RazorHelperAsync()),
            RunGroupAsync(browser, "Map", (test, anna, ben) => test.MapAsync(anna, ben)),
            RunGroupAsync(browser, "Unreadable files and both parents", (test, _, ben) => test.KeepsFormAsync(ben)),
            RunGroupAsync(browser, "Export", (test, _, _) => test.ExportFilesAsync()),
            RunGroupAsync(browser, "Untouched inline form", (test, _, _) => test.UntouchedInlineFormAsync()),
            RunGroupAsync(browser, "Missing places", (test, _, _) => test.MissingPlacesAsync()),
            RunGroupAsync(browser, "Refused save and addresses", (test, anna, ben) => test.RefusedSaveAsync(anna, ben)),
            RunGroupAsync(browser, "Failed save", (test, anna, ben) => test.FailedSaveAsync(anna, ben)));

        var failed = results.Sum(r => r.Failures);
        var total = results.Sum(r => r.Checks);
        if (total == 0)
        {
            Console.WriteLine($"There is no group with '{only}' in its name.");
            return 1;
        }

        Console.WriteLine(failed == 0 ? $"All {total} checks passed." : $"{failed} of {total} checks failed.");
        return failed;
    }

    private static async Task<(int Checks, int Failures)> RunGroupAsync(IBrowser browser, string name, Func<BrowserTest, int, int, Task> run)
    {
        if (onlyGroups is not null && !name.Contains(onlyGroups, StringComparison.OrdinalIgnoreCase))
        {
            return (0, 0);
        }

        await Slots.WaitAsync();
        try
        {
            return await RunInSlotAsync(browser, name, run);
        }
        finally
        {
            Slots.Release();
        }
    }

    private static async Task<(int Checks, int Failures)> RunInSlotAsync(IBrowser browser, string name, Func<BrowserTest, int, int, Task> run)
    {
        var watch = Stopwatch.StartNew();
        await using var app = await TestApp.StartAsync();
        await using var context = await browser.NewContextAsync(new() { Locale = "en-US" });
        await context.AddInitScriptAsync(
            "window.__asked = 0; window.__answer = false; window.confirm = () => { window.__asked++; return window.__answer; };");
        await context.AddInitScriptAsync(SaveDialog);
        var scriptErrors = new ConcurrentQueue<string>();
        context.WebError += (_, e) => scriptErrors.Enqueue(e.Error);
        context.Console += (_, e) =>
        {
            if (e.Type == "error")
            {
                scriptErrors.Enqueue($"{e.Text} ({e.Location})");
            }
        };
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(10000);

        var test = new BrowserTest(page, app.Url, app.Directory);
        try
        {
            var anna = await test.NewPersonAsync("Anna", "Female");
            var ben = await test.NewPersonAsync("Ben", "Male");
            test.Check(anna > 0 && ben > anna, $"creates the test people Anna ({anna}) and Ben ({ben})");
            await run(test, anna, ben);
            foreach (var (from, errors) in new[] { ("app logged", app.Errors()), ("browser reported", scriptErrors.ToArray()) })
            {
                var unexpected = errors.Where(e => !test.expectedErrors.Exists(part => e.Contains(part, StringComparison.Ordinal))).ToList();
                test.Check(unexpected.Count == 0, $"the {from} no unexpected error{string.Concat(unexpected.Select(e => $"\n{e}"))}");
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The rest of this group cannot run, but the other groups go on.
            test.Check(false, $"'{name}' stopped: {e}");
        }
        finally
        {
            // In one piece, so that the groups do not mix.
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"--- {name} ({app.Url}, {watch.Elapsed.TotalSeconds:0.0} s)\n{test.output}"));
        }

        return (test.checks, test.failures);
    }

    /// <summary>The field with this label, not the level of certainty beside it.</summary>
    private ILocator Field(string label) => page.GetByLabel(label).And(page.Locator(":not(.certainty)"));

    /// <summary>The dropdown with the places used before.</summary>
    private ILocator Place(string label) => page.GetByLabel(label, new() { Exact = true }).And(page.Locator("select:not(.certainty)"));

    /// <summary>The text field that "+ New place…" opens.</summary>
    private ILocator NewPlace(string label) => page.GetByLabel($"New: {label}", new() { Exact = true });

    private async Task TypeNewPlaceAsync(string label, string place)
    {
        await Place(label).SelectOptionAsync("new");
        await NewPlace(label).FillAsync(place);
        await SettleAsync();
    }

    private async Task MediaTabAsync()
    {
        await page.GetByRole(AriaRole.Tab, new() { Name = "Media" }).ClickAsync();
        await SettleAsync();
    }

    private async Task<int> NewPersonAsync(string firstName, string sex)
    {
        await GoAsync("person/new");
        await Field("First name 1").FillAsync(firstName);
        await Field("Sex").SelectOptionAsync(sex);
        await SettleAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.WaitForURLAsync(AnyPersonPage());
        return int.Parse(AnyPersonPage().Match(page.Url).Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private async Task SaveAsync(int id)
    {
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.WaitForURLAsync(PersonPage(id));
    }

    /// <summary>Looks again until the page is as expected, for at most 5 seconds: on a busy computer it reacts later.</summary>
    private async Task CheckAsync(Func<Task<bool>> condition, string what)
    {
        var watch = Stopwatch.StartNew();
        var ok = await condition();
        while (!ok && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            await page.WaitForTimeoutAsync(100);
            ok = await condition();
        }

        Check(ok, what);
    }

    private void Check(bool ok, string what)
    {
        checks++;
        output.AppendLine(CultureInfo.InvariantCulture, $"{(ok ? "PASS" : "FAIL")} {sinceLastCheck.Elapsed.TotalSeconds,6:0.00} s  {what}");
        sinceLastCheck.Restart();
        if (!ok)
        {
            failures++;
        }
    }

    private async Task GoAsync(string path)
    {
        await page.GotoAsync(new Uri(baseUrl, path).ToString());
        await ReadyAsync();
    }

    // The page is first sent as plain HTML, where a click is lost. Once the interactive circuit has taken over, Blazor keeps its handlers
    // in a property "_blazorEvents_<n>" of the elements; the language buttons have one on every page. Then the page may still load its data.
    private async Task ReadyAsync()
    {
        await page.WaitForFunctionAsync("""
            () => Object.keys(document.querySelector('.language button') ?? {}).some(k => k.startsWith('_blazorEvents_'))
                && document.querySelector('h1')
                && !Array.from(document.querySelectorAll('main p')).some(p => p.textContent === 'Loading …')
            """);
        await SettleAsync();
    }

    private Task SettleAsync() => page.WaitForTimeoutAsync(400);

    /// <summary>Whether the browser would ask before the tab is closed or reloaded.</summary>
    private Task<bool> AsksBeforeClosingAsync() => page.EvaluateAsync<bool>("!window.dispatchEvent(new Event('beforeunload', { cancelable: true }))");

    private Task<int> AskedAsync() => page.EvaluateAsync<int>("window.__asked");

    private bool IsEditPage() => page.Url.EndsWith("/edit", StringComparison.Ordinal);

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static Regex PersonPage(int id) => new($"/person/{id}$");

    private static string Photo(string name) => Path.Combine(AppContext.BaseDirectory, "Photos", name);

    [GeneratedRegex(@"/person/(\d+)$")]
    private static partial Regex AnyPersonPage();
}
