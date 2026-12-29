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
    private readonly StringBuilder output = new();
    private int checks;
    private int failures;

    /// <summary>
    /// Runs the groups at the same time, each with an app and a database of its own. Within a group the order matters:
    /// Escape needs the marriage of the spouse check, and the export has the father and the nickname in it.
    /// </summary>
    public static async Task<int> RunAsync()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "chrome", Headless = true });
        var results = await Task.WhenAll(
            RunGroupAsync(browser, "Spouse and Escape", async (test, anna, ben) =>
            {
                await test.OneSpouseAsync(anna, ben);
                await test.EscapeAsync(ben);
                await test.CardsAsync(anna, ben);
                await test.StyleAsync(ben);
                await test.CertaintyAsync(ben);
                await test.MarriagePhotoAsync(anna, ben);
                await test.InlineMarriageAsync(anna, ben);
            }),
            RunGroupAsync(browser, "Tabs and photos", async (test, _, ben) =>
            {
                await test.TabsAsync(ben);
                await test.PhotoAsync(ben);
                await test.PhotoDropAsync(ben);
                await test.LargePhotoAsync(ben);
            }),
            RunGroupAsync(browser, "Missing places", (test, _, _) => test.MissingPlacesAsync()),
            RunGroupAsync(browser, "Map", (test, anna, ben) => test.MapAsync(anna, ben)),
            RunGroupAsync(browser, "Parents, nicknames, export and import", async (test, anna, ben) =>
            {
                await test.NewParentAsync(ben);
                await test.FamilyPartAsync(ben);
                await test.NicknameAsync(anna, ben);
                await test.ExportAndImportAsync();
            }),
            RunGroupAsync(browser, "Nothing lost on Save", (test, anna, ben) => test.NothingLostAsync(anna, ben)),
            RunGroupAsync(browser, "Unreadable files and both parents", (test, _, ben) => test.KeepsFormAsync(ben)),
            RunGroupAsync(browser, "Refused save and addresses", (test, anna, ben) => test.RefusedSaveAsync(anna, ben)));

        var failed = results.Sum(r => r.Failures);
        var total = results.Sum(r => r.Checks);
        Console.WriteLine(failed == 0 ? $"All {total} checks passed." : $"{failed} of {total} checks failed.");
        return failed;
    }

    private static async Task<(int Checks, int Failures)> RunGroupAsync(IBrowser browser, string name, Func<BrowserTest, int, int, Task> run)
    {
        var watch = Stopwatch.StartNew();
        await using var app = await TestApp.StartAsync();
        await using var context = await browser.NewContextAsync(new() { Locale = "en-US" });
        await context.AddInitScriptAsync(
            "window.__asked = 0; window.__answer = false; window.confirm = () => { window.__asked++; return window.__answer; };");
        await context.AddInitScriptAsync(SaveDialog);
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(10000);

        var test = new BrowserTest(page, app.Url, app.Directory);
        try
        {
            var anna = await test.NewPersonAsync("Anna", "Female");
            var ben = await test.NewPersonAsync("Ben", "Male");
            test.Check(anna > 0 && ben > anna, $"creates the test people Anna ({anna}) and Ben ({ben})");
            await run(test, anna, ben);
        }
        catch (Exception e) when (e is PlaywrightException or TimeoutException)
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

    private async Task OneSpouseAsync(int anna, int ben)
    {
        await GoAsync($"person/{ben}/edit");
        var add = page.Locator("select[aria-label='+ Add spouse…']");
        await CheckAsync(async () => await add.CountAsync() == 1, "shows the spouse dropdown while no spouse is chosen");
        await CheckAsync(async () => await page.GetByText("No spouse recorded.").CountAsync() == 1, "says 'No spouse recorded.'");

        await add.SelectOptionAsync(Id(anna));
        await SettleAsync();
        await CheckAsync(async () => await add.CountAsync() == 0, "hides the dropdown once a spouse is chosen");
        await CheckAsync(async () => await page.Locator("legend", new() { HasTextString = "Spouse" }).First.InnerTextAsync() == "Spouse", "calls the box 'Spouse'");

        await page.Locator("button.remove[aria-label^='Remove Anna']").ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await add.CountAsync() == 1, "shows the dropdown again after removing the spouse");

        await add.SelectOptionAsync(Id(anna));
        await SettleAsync();
        await SaveAsync(ben);
        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await page.Locator("ul.picked li", new() { HasTextString = "Anna" }).CountAsync() == 1 && await add.CountAsync() == 0,
            "keeps the saved spouse, still without a dropdown");
    }

    /// <summary>The field with this label, not the level of certainty beside it.</summary>
    private ILocator Field(string label) => page.GetByLabel(label).And(page.Locator(":not(.certainty)"));

    private async Task CertaintyAsync(int ben)
    {
        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await page.GetByLabel("Father").Locator("xpath=ancestor::fieldset").Locator(".certainty").CountAsync() == 0, "the relatives have no level of certainty");
        await page.GetByText("+ Add first name").ClickAsync();
        await SettleAsync();
        await page.Locator(".first-name input").Nth(1).FillAsync("Karl");
        await page.GetByLabel("Certainty: First name 2").SelectOptionAsync("SpellingDoubts");
        await Field("Date of birth").FillAsync("1850");
        await page.GetByLabel("Certainty: Date of birth").SelectOptionAsync("Doubts");
        await SettleAsync();
        await page.Locator(".first-name").Nth(1).GetByLabel("Move up").ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await page.GetByLabel("Certainty: First name 1").InputValueAsync() == "SpellingDoubts"
            && await page.GetByLabel("Certainty: First name 2").InputValueAsync() == "Sure", "each first name keeps its own level when it is moved");
        await CheckAsync(async () => await page.EvaluateAsync<bool>("""
            () => {
                const picture = s => getComputedStyle(s).backgroundImage.split('/').pop().split('.')[0];
                return [...document.querySelectorAll('.certainty')].every(s => s.offsetWidth < 45 && s.offsetHeight > 20 && getComputedStyle(s).color === 'rgba(0, 0, 0, 0)'
                    && picture(s) === { Sure: 'sure', SpellingDoubts: 'spelling-doubts', Doubts: 'doubts' }[s.value]);
            }
            """), "closed, the levels show only their sign: check mark, letter on a wavy line or question mark");
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator("dd.uncertain").InnerTextAsync() == "Karl: Spelling doubts\nDate of birth: Doubts", "the person page says what is not sure");
        await CheckAsync(async () => await page.Locator("h1 .spelling-doubts").InnerTextAsync() == "Karl", "and underlines only that first name");

        await GoAsync($"family/{ben}");
        await CheckAsync(async () => await page.Locator($".graph-card[href='family/{ben}'] .dates.doubts").CountAsync() == 1, "so does the card with the date");

        await GoAsync($"person/{ben}/edit");
        await page.Locator(".first-name").Nth(0).GetByLabel("Remove").ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await page.GetByLabel("Certainty: First name 1").InputValueAsync() == "Sure", "removing a first name takes its level with it");
        await Field("Date of birth").FillAsync("");
        await SettleAsync();
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator("dd.uncertain").CountAsync() == 0, "an empty date has nothing to doubt");
    }

    private async Task EscapeAsync(int ben)
    {
        await GoAsync($"person/{ben}/edit");
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForURLAsync(PersonPage(ben));
        await CheckAsync(async () => await AskedAsync() == 0, "Escape leaves an unchanged form without asking");

        await GoAsync($"person/{ben}/edit");
        await Field("Date of birth").FillAsync("1850");
        await page.Keyboard.PressAsync("Escape");
        await SettleAsync();
        await CheckAsync(async () => await AskedAsync() == 1 && IsEditPage(), "Escape right after typing asks first, and No stays");
        await page.EvaluateAsync("window.__answer = true");
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForURLAsync(PersonPage(ben));
        Check(true, "Yes leaves the form");
        await page.EvaluateAsync("window.__answer = false; window.__asked = 0");

        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Father").SelectOptionAsync("new");
        await SettleAsync();
        await page.Locator(".new-person input").First.FocusAsync();
        await page.Keyboard.PressAsync("Escape");
        await SettleAsync();
        await CheckAsync(async () => await page.Locator(".new-person").CountAsync() == 0 && IsEditPage(), "Escape in the inline 'New father' form closes only that form");

        await page.Locator("details.menu summary").First.ClickAsync();
        await SettleAsync();
        await page.Keyboard.PressAsync("Escape");
        await SettleAsync();
        await CheckAsync(async () => await page.Locator("details.menu[open]").CountAsync() == 0 && IsEditPage(), "Escape closes an open menu, but not the form");

        await GoAsync($"person/{ben}");
        await page.Locator("a[href^='marriage/']").First.ClickAsync();
        await page.WaitForURLAsync(new Regex("/marriage/"));
        await ReadyAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForURLAsync(PersonPage(ben));
        Check(true, "Escape cancels the marriage form");

        await GoAsync("groups/new");
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForURLAsync(new Regex("/groups$"));
        Check(true, "Escape cancels the group form");
    }

    private async Task CardsAsync(int anna, int ben)
    {
        // With all lines a card can have, except the birth name.
        await GoAsync($"person/{anna}/edit");
        await page.GetByRole(AriaRole.Button, new() { Name = "+ Add first name" }).First.ClickAsync();
        await SettleAsync();
        await page.Locator(".first-name input").Nth(1).FillAsync("Sophia");
        await Field("Date of birth").FillAsync("12 September 1850");
        await Field("Date of death").FillAsync("24 November 1920");
        await SaveAsync(anna);

        await GoAsync($"family/{ben}");
        var card = page.Locator($".graph-card[href='family/{anna}']");
        await CheckAsync(async () => await card.EvaluateAsync<bool>("""
            card => {
                const lines = [...card.querySelectorAll('.text > *')];
                return lines.length === 4 && lines.every(l => parseFloat(getComputedStyle(l).fontSize) >= 12 && l.scrollWidth <= l.clientWidth)
                    && card.scrollHeight <= card.clientHeight;
            }
            """), "all its lines are at least 12 px large and fit into it");

        // Anna and Ben are married. The size is compared with the card, as the tree is zoomed.
        await CheckAsync(async () => await card.EvaluateAsync<bool>("""
            card => {
                const ring = document.querySelector('.ring').getBoundingClientRect();
                const zoom = card.getBoundingClientRect().width / card.offsetWidth;
                return ring.width / zoom >= 30 && [...document.querySelectorAll('.graph-card')].map(c => c.getBoundingClientRect())
                    .every(c => c.right <= ring.left || c.left >= ring.right);
            }
            """), "the rings are large and fit between the cards of the couple");

        await card.ClickAsync();
        await page.WaitForURLAsync(new Uri(baseUrl, $"family/{anna}").ToString());
        await CheckAsync(async () => await page.Locator($".graph-card.root[href='family/{anna}']").CountAsync() == 1, "a click centres the family on the person");
        await SettleAsync();
        await card.DblClickAsync();
        await page.WaitForURLAsync(new Uri(baseUrl, $"person/{anna}/edit").ToString());
        Check(true, "a double click opens the edit form");
    }

    private async Task StyleAsync(int ben)
    {
        async Task ChooseAsync(string style)
        {
            await page.Locator(".style-picker summary").ClickAsync();
            await page.Locator(".style-picker button", new() { HasTextString = style }).ClickAsync();
            await SettleAsync();
        }

        async Task<bool> IsAsync(string style) => await page.Locator("html").GetAttributeAsync("data-style") == (style == "Gothic" ? "gothic" : "modern")
            && await page.Locator(".style-picker button[aria-current]").TextContentAsync() == style;

        await GoAsync($"person/{ben}/edit");
        await CheckAsync(() => IsAsync("Modern"), "the usual style comes first");
        await TypeNewPlaceAsync("Place of death", "Shelbyville");
        await ChooseAsync("Gothic");
        await CheckAsync(async () => await IsAsync("Gothic") && await NewPlace("Place of death").InputValueAsync() == "Shelbyville",
            "the style 'Gothic' applies at once and keeps what was typed");
        await CheckAsync(async () => await page.EvaluateAsync<bool>("""
            [...document.querySelectorAll('.form label, .form select, .form textarea, .form input:not([type=file])')]
                .every(e => getComputedStyle(e).fontFamily.includes('Unifraktur') && parseFloat(getComputedStyle(e).fontSize) > 16)
            """), "the form is in blackletter, larger than usual");
        await CheckAsync(async () => await page.EvaluateAsync<bool>("document.fonts.ready.then(() => [...document.fonts].some(f => f.family.includes('Unifraktur') && f.status === 'loaded'))"),
            "its blackletter font is loaded from the app");
        await CheckAsync(async () => await page.EvaluateAsync<bool>("""
            async () => {
                const css = document.querySelector('link[href*="gothic"]').href;
                const urls = [...(await (await fetch(css)).text()).matchAll(/url\("?([^")]+)"?\)/g)].map(m => new URL(m[1], css));
                return urls.length > 5 && (await Promise.all(urls.map(async u => (await fetch(u)).ok))).every(ok => ok);
            }
            """), "all its ornaments are there");
        await Place("Place of death").SelectOptionAsync("");
        await SettleAsync();
        await GoAsync($"family/{ben}");
        await CheckAsync(() => IsAsync("Gothic"), "the style stays when the page is loaded again");
        await page.SetViewportSizeAsync(1210, 720);
        await CheckAsync(async () => await page.EvaluateAsync<bool>("(h => h.scrollWidth <= h.clientWidth && h.querySelector('.brand').getClientRects().length === 1 && h.offsetHeight < 80)(document.querySelector('.header'))"),
            "the title bar fits on one line, also in a window of medium width");
        await page.SetViewportSizeAsync(1280, 720);
        await ChooseAsync("Modern");
        await CheckAsync(() => IsAsync("Modern"), "'Modern' brings the usual style back");
    }

    /// <summary>The lists of spouses and children are as wide as their box; the signs of certainty in the form opened there must not be.</summary>
    private async Task NewSpouseFieldsAsync()
    {
        await page.Locator(".boxes select").First.SelectOptionAsync("new");
        await page.Locator(".new-person").WaitForAsync();
        await CheckAsync(() => page.EvaluateAsync<bool>("""
            () => {
                const width = e => e.getBoundingClientRect().width;
                const signs = [...document.querySelectorAll('.new-person .certainty')];
                const fields = [...document.querySelectorAll('.new-person :is(input, select:not(.certainty))')];
                return signs.length > 0 && signs.every(e => width(e) < 50) && fields.every(e => width(e) > 150);
            }
            """), "in the inline form for a new spouse the fields are wide and the signs of certainty small");
        await page.Locator(".new-person [data-cancel]").ClickAsync();
        await page.Locator(".new-person").WaitForAsync(new() { State = WaitForSelectorState.Detached });
    }

    /// <summary>The dropdown of the family view, with Ben and his father Carl.</summary>
    private async Task FamilyPartAsync(int ben)
    {
        var part = page.Locator(".view-options select");
        var cards = page.Locator(".graph-card");
        var inLaws = page.GetByLabel("In-laws");

        await GoAsync($"family/{ben}");
        await CheckAsync(async () => await part.InputValueAsync() == "Everyone" && await cards.CountAsync() == 2, "the family view starts with the whole family");
        await part.SelectOptionAsync("Offspring only");
        await SettleAsync();
        await CheckAsync(async () => await cards.CountAsync() == 1 && await inLaws.IsDisabledAsync(), "'Offspring only' hides the father, and 'In-laws' is off");
        await part.SelectOptionAsync("Ancestors only");
        await SettleAsync();
        await CheckAsync(async () => await cards.CountAsync() == 2, "'Ancestors only' shows the father");

        await cards.Filter(new() { HasTextString = "Carl" }).ClickAsync();
        await page.Locator(".graph-card.root", new() { HasTextString = "Carl" }).WaitForAsync();
        await CheckAsync(async () => await cards.CountAsync() == 1, "'Ancestors only' hides the son of the father");
        await part.SelectOptionAsync("Offspring only");
        await SettleAsync();
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await part.InputValueAsync() == "Children" && await cards.CountAsync() == 2, "'Offspring only' shows the son, also after loading the page again");
        await part.SelectOptionAsync("Whole family");
        await SettleAsync();
        await CheckAsync(async () => await inLaws.IsEnabledAsync(), "'Whole family' turns 'In-laws' on again");

        var line = page.Locator(".child-line").First;
        var slider = page.GetByLabel("Line Sharpness", new() { Exact = true });
        await CheckAsync(async () => (await line.GetAttributeAsync("d"))!.Contains('C', StringComparison.Ordinal), "the lines of the family tree are curves");
        var menu = page.Locator(".look-menu summary");
        await CheckAsync(async () => !await slider.IsVisibleAsync(), "the slider 'Line Sharpness' is in the closed menu 'Look'");
        await menu.ClickAsync();
        await slider.FillAsync("200");
        await SettleAsync();
        await CheckAsync(async () => !(await line.GetAttributeAsync("d"))!.Contains('C', StringComparison.Ordinal), "the slider 'Line Sharpness' on the right gives right angles");
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await slider.InputValueAsync() == "200" && !(await line.GetAttributeAsync("d"))!.Contains('C', StringComparison.Ordinal),
            "the right angles stay when the page is loaded again");
        await menu.ClickAsync();
        await slider.FillAsync("100");
        await SettleAsync();
        var (size, usual) = (await page.Locator(".graph").GetAttributeAsync("style"), await line.GetAttributeAsync("d"));
        await slider.FillAsync("0");
        await SettleAsync();
        await CheckAsync(async () => await line.GetAttributeAsync("d") != usual && await page.Locator(".graph").GetAttributeAsync("style") == size && await slider.IsVisibleAsync(),
            "on the left the curves get softer, the tree keeps its size and the menu stays open");
        await slider.FillAsync("100");
        await SettleAsync();

        var width = page.GetByLabel("Line Width", new() { Exact = true });
        Task<string> DrawnAsync() => line.EvaluateAsync<string>("e => getComputedStyle(e).strokeWidth");
        await CheckAsync(async () => await DrawnAsync() == "5px", "the lines are 5 pixels wide");
        await width.FillAsync("2");
        await SettleAsync();
        await CheckAsync(async () => await DrawnAsync() == "2px", "the slider 'Line Width' makes them thinner");
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await DrawnAsync() == "2px", "the width stays when the page is loaded again");
        await menu.ClickAsync();
        await width.FillAsync("5");
        await SettleAsync();
        await page.Keyboard.PressAsync("Escape");
    }

    private async Task NewParentAsync(int ben)
    {
        await GoAsync($"person/{ben}/edit");
        await NewSpouseFieldsAsync();
        var father = page.GetByLabel("Father");
        await father.SelectOptionAsync("new");
        await page.Locator(".new-person").WaitForAsync();
        await Field("First name 1").And(page.Locator(".new-person *")).FillAsync("Carl");
        await page.Locator(".new-person").GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await page.Locator(".new-person").CountAsync() == 0
            && (await father.Locator("option:checked").InnerTextAsync()).Contains("Carl", StringComparison.Ordinal),
            "'+ New person…' as father adds Carl and chooses him");

        await SaveAsync(ben);
        await GoAsync($"person/{ben}/edit");
        var chosen = await father.InputValueAsync();
        await CheckAsync(async () => int.TryParse(chosen, CultureInfo.InvariantCulture, out var id) && id > 0
            && (await father.Locator("option:checked").InnerTextAsync()).Contains("Carl", StringComparison.Ordinal),
            "saves the new father with the person");
    }

    private async Task NicknameAsync(int anna, int ben)
    {
        await GoAsync("groups/new");
        await page.GetByLabel("Name").FillAsync("Grandchildren");
        await page.Locator("select[aria-label='+ Add member…']").SelectOptionAsync(Id(anna));
        await SettleAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.WaitForURLAsync(new Regex("/groups$"));

        await GoAsync($"person/{ben}/edit");
        await page.EvaluateAsync("window.__answer = false; window.__asked = 0");
        var field = page.GetByLabel("Called by Grandchildren");
        await field.FillAsync("Opa");
        await page.Keyboard.PressAsync("Escape");
        await SettleAsync();
        await CheckAsync(async () => await AskedAsync() == 1 && IsEditPage(), "counts a typed nickname as an unsaved change");

        await SaveAsync(ben);
        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await field.InputValueAsync() == "Opa", "saves the nickname and shows it again");
        await GoAsync("groups");
        await CheckAsync(async () => await page.GetByText("„Opa“").CountAsync() == 1, "lists the nickname on the Groups page");
    }

    private async Task MarriagePhotoAsync(int anna, int ben)
    {
        async Task OpenAsync()
        {
            await GoAsync($"person/{ben}");
            await page.Locator("a[href^='marriage/']").First.ClickAsync();
            await page.WaitForURLAsync(new Regex("/marriage/"));
            await ReadyAsync();
        }

        await OpenAsync();
        await page.EvaluateAsync("window.__answer = false; window.__asked = 0");
        await page.Locator("input[type=file]").SetInputFilesAsync([Photo("dated.jpg"), Photo("undated.jpg")]);
        await page.Locator(".photo-warning").WaitForAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.Locator("p.error").First.WaitForAsync();
        await CheckAsync(async () => (await page.Locator("p.error").First.InnerTextAsync()).Contains("Please decide first", StringComparison.Ordinal),
            "the marriage form takes photos and asks about one without a date");
        await page.GetByRole(AriaRole.Button, new() { Name = "Use it anyway" }).ClickAsync();
        await SettleAsync();
        await page.Keyboard.PressAsync("Escape");
        await SettleAsync();
        await CheckAsync(async () => await AskedAsync() == 1 && page.Url.Contains("/marriage/", StringComparison.Ordinal), "counts a new photo as an unsaved change");
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.WaitForURLAsync(PersonPage(ben));

        foreach (var spouse in new[] { ben, anna })
        {
            await GoAsync($"person/{spouse}");
            await CheckAsync(async () => await page.Locator("img.portrait[src^='photos/marriage/'][data-hover*=' & '][data-hover*='1985']").CountAsync() == 1
                && await page.Locator(".portrait-thumb").CountAsync() == 2, "the page of each spouse shows the photos of the couple");
        }

        await GoAsync($"family/{ben}");
        var photo = page.Locator(".ring-photo");
        await CheckAsync(async () => await photo.CountAsync() == 1 && await photo.EvaluateAsync<bool>("""
            photo => {
                const box = photo.getBoundingClientRect();
                return box.width > 0 && [...document.querySelectorAll('.graph-card')].map(c => c.getBoundingClientRect())
                    .every(c => c.right <= box.left || c.left >= box.right || c.bottom <= box.top || c.top >= box.bottom);
            }
            """), "the tree shows the first one at the rings, beside the cards");
        await photo.HoverAsync();
        await SettleAsync();
        await CheckAsync(async () => await page.Locator(".hover-photos.large img").EvaluateAllAsync<bool>(
            "l => l.length === 2 && l.every(i => i.complete && i.naturalWidth > 0 && i.getBoundingClientRect().width >= 150 && i.getBoundingClientRect().bottom <= innerHeight && i.getBoundingClientRect().right <= innerWidth)"),
            "hovering over it shows all of them large");
        await page.Mouse.MoveAsync(0, 0);

        await OpenAsync();
        for (var left = 2; left > 0; left--)
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Remove photo" }).First.ClickAsync();
            await SettleAsync();
        }

        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.WaitForURLAsync(PersonPage(ben));
        await SettleAsync();
        await CheckAsync(async () => await page.Locator("img.portrait").CountAsync() == 0, "and they can be removed again");
    }

    private async Task InlineMarriageAsync(int anna, int ben)
    {
        var date = page.GetByLabel("Date of marriage");
        await GoAsync($"person/{ben}/edit");
        await page.EvaluateAsync("window.__answer = false; window.__asked = 0");
        await date.FillAsync("gibberish");
        await page.Keyboard.PressAsync("Escape");
        await SettleAsync();
        await CheckAsync(async () => await AskedAsync() == 1 && IsEditPage(), "the person form counts a typed date of marriage as an unsaved change");
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.Locator("p.error").First.WaitForAsync();
        await CheckAsync(async () => (await page.Locator("p.error").First.InnerTextAsync()).Contains("date of marriage", StringComparison.Ordinal)
            && await date.InputValueAsync() == "gibberish", "refuses an unclear date of marriage and keeps the input");

        await date.FillAsync("12 May 1875");
        await page.GetByLabel("Divorced").CheckAsync();
        await SettleAsync();
        await page.GetByLabel("Date of divorce").FillAsync("1880");
        await page.Locator(".marriage-photos summary").ClickAsync();
        await page.Locator(".marriage-photos input[type=file]").SetInputFilesAsync(Photo("dated.jpg"));
        await page.Locator(".marriage-photos .photo-item").WaitForAsync();
        await SaveAsync(ben);

        await GoAsync($"person/{anna}");
        await CheckAsync(async () => (await page.Locator(".spouse").InnerTextAsync()) is var text && text.Contains("married 12 May 1875", StringComparison.Ordinal)
            && text.Contains("divorced 1880", StringComparison.Ordinal) && await page.Locator("img.portrait[src^='photos/marriage/']").CountAsync() == 1,
            "saves the marriage and its photo together with the person");

        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await date.InputValueAsync() == "12 May 1875" && await page.Locator(".marriage-photos .photo-item").CountAsync() == 1, "and shows them again");

        // The dropdowns must show the stored places, however late the list of places arrives.
        await TypeNewPlaceAsync("Place of marriage", "Capital City");
        await TypeNewPlaceAsync("Place of birth", "Brockway");
        await SaveAsync(ben);
        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await page.Locator("select[aria-label='Place of marriage']").InputValueAsync() == "=Capital City"
            && await page.Locator("select[aria-label='Place of birth']").InputValueAsync() == "=Brockway", "shows the stored places in the dropdowns");

        await GoAsync($"person/{ben}");
        await page.Locator("a[href^='marriage/']").First.ClickAsync();
        await page.WaitForURLAsync(new Regex("/marriage/"));
        await ReadyAsync();
        await CheckAsync(async () => await page.Locator("select[aria-label='Place of marriage']").InputValueAsync() == "=Capital City", "so does the marriage form");
        await GoAsync($"person/{ben}/edit");

        // Removing the spouse removes the marriage; a new person as spouse gets the details entered with them.
        await page.Locator("button.remove[aria-label^='Remove Anna']").ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await date.CountAsync() == 0, "hides the marriage together with the spouse");
        await page.Locator("select[aria-label='+ Add spouse…']").SelectOptionAsync("new");
        await SettleAsync();
        await page.Locator(".new-person input").First.FillAsync("Clara");
        await page.Locator(".new-person .button.primary, .new-person .actions button").First.ClickAsync();
        await SettleAsync();
        await date.FillAsync("1890");
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator(".spouse").InnerTextAsync() is var text && text.Contains("Clara", StringComparison.Ordinal) && text.Contains("married 1890", StringComparison.Ordinal),
            "a new person as spouse gets the marriage entered with them");
    }

    private async Task PhotoAsync(int ben)
    {
        var undated = Photo("undated.jpg");
        var dated = Photo("dated.jpg");
        var file = page.Locator("input[type=file]");
        var listed = page.Locator(".photo-list img.portrait-preview");
        var warning = page.Locator(".photo-warning");

        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await file.SetInputFilesAsync(undated);
        await warning.WaitForAsync();
        await CheckAsync(async () => (await warning.Locator("img").GetAttributeAsync("src"))?.StartsWith("data:", StringComparison.Ordinal) == true
            && await listed.CountAsync() == 0, "shows a photo without a date with a warning, not yet in the list");

        await page.GetByRole(AriaRole.Tab, new() { Name = "Details" }).ClickAsync();
        await SettleAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.Locator("p.error").First.WaitForAsync();
        await CheckAsync(async () => (await page.Locator("p.error").First.InnerTextAsync()).Contains("Please decide first", StringComparison.Ordinal),
            "refuses to save until it is decided");
        await CheckAsync(async () => await page.GetByRole(AriaRole.Tab, new() { Name = "Media" }).GetAttributeAsync("aria-selected") == "true" && await warning.IsVisibleAsync(),
            "switches to the Media tab, where the undecided photo is");

        await page.GetByRole(AriaRole.Button, new() { Name = "Don't use it" }).ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await warning.CountAsync() == 0 && await listed.CountAsync() == 0, "'Don't use it' drops the photo");

        await file.SetInputFilesAsync(undated);
        await warning.WaitForAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Use it anyway" }).ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await warning.CountAsync() == 0 && await listed.CountAsync() == 1, "'Use it anyway' adds it to the list");
        await SaveAsync(ben);
        var first = await page.Locator("img.portrait").GetAttributeAsync("src");
        var saved = await page.APIRequest.GetAsync(new Uri(baseUrl, first!).ToString());
        await CheckAsync(async () => saved.Status == 200 && (await saved.BodyAsync()).Length == new FileInfo(undated).Length, "saves that photo");
        await CheckAsync(async () => await page.Locator(".portrait-thumb").CountAsync() == 0, "shows no miniatures for a single photo");

        // Two files at once: the dated one is added, the undated one waits for a decision.
        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await file.SetInputFilesAsync([dated, undated]);
        await warning.WaitForAsync();
        await CheckAsync(async () => await listed.CountAsync() == 2 && await warning.CountAsync() == 1, "takes several files at once, asking only about the undated one");
        var newMeta = await listed.Nth(1).GetAttributeAsync("data-hover") ?? "";
        var savedMeta = await listed.Nth(0).GetAttributeAsync("data-hover") ?? "";
        Check(newMeta.Contains("Taken", StringComparison.Ordinal) && newMeta.Contains("1985", StringComparison.Ordinal) && newMeta.Contains(" px", StringComparison.Ordinal),
            $"the hover text of a new photo says when it was taken and its size ({newMeta.ReplaceLineEndings(" | ")})");
        Check(savedMeta.Contains("No camera data", StringComparison.Ordinal) && savedMeta.Contains("KB", StringComparison.Ordinal),
            $"a saved photo has such a hover text too ({savedMeta.ReplaceLineEndings(" | ")})");
        await CheckAsync(async () => await page.Locator(".photo-meta").CountAsync() == 0, "shows no metadata below the pictures");
        await listed.Nth(1).HoverAsync();
        await SettleAsync();
        await CheckAsync(async () => (await page.Locator(".hover-text").InnerTextAsync()).Contains("Taken", StringComparison.Ordinal), "shows the metadata when hovering over the picture");
        await page.Mouse.MoveAsync(0, 0);
        await page.GetByRole(AriaRole.Button, new() { Name = "Don't use it" }).ClickAsync();
        await SettleAsync();
        await page.Locator(".photo-item").Nth(1).GetByRole(AriaRole.Button, new() { Name = "Main photo, shown in the family tree" }).ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => (await listed.First.GetAttributeAsync("src"))?.StartsWith("data:", StringComparison.Ordinal) == true,
            "the star makes the new photo the first one");
        await SaveAsync(ben);
        await SettleAsync();

        var main = await page.Locator("img.portrait").GetAttributeAsync("src");
        await CheckAsync(async () => main != first && await page.Locator("img.portrait[data-hover*='1985']").CountAsync() == 1,
            "shows the main photo large on the person page, with when it was taken");
        await CheckAsync(async () => await page.Locator(".portrait-thumb").CountAsync() == 2, "shows miniatures of both photos");
        await page.Locator(".portrait-thumb").Nth(1).ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await page.Locator("img.portrait").GetAttributeAsync("src") == first, "a click on a miniature shows that photo large");

        await GoAsync($"family/{ben}");
        await CheckAsync(async () => await page.Locator($".graph-card[href='family/{ben}'] img.thumb").GetAttributeAsync("src") == main,
            "the family view shows the main photo");
        await CheckAsync(async () => await page.Locator($".graph-card[href='family/{ben}']").EvaluateAsync<bool>("""
            card => {
                const photo = card.querySelector('.thumb'), name = card.querySelector('.name');
                return photo.offsetWidth === 64 && photo.offsetHeight === 80 && photo.offsetParent === card && photo.offsetLeft < 10 && card.scrollHeight <= card.clientHeight && name.scrollWidth <= name.clientWidth;
            }
            """), "large enough, and it fits into the card beside the name");
        await page.Locator($".graph-card[href='family/{ben}'] .thumb-box").HoverAsync();
        await SettleAsync();
        var all = page.Locator(".hover-photos img");
        await CheckAsync(async () => await all.CountAsync() == 2 && await all.Nth(0).GetAttributeAsync("src") == main && await all.Nth(1).GetAttributeAsync("src") == first
            && (await all.Nth(0).BoundingBoxAsync())!.X < (await all.Nth(1).BoundingBoxAsync())!.X, "hovering over it shows all photos of the person, the main one at the left");
        await CheckAsync(async () => (await page.Locator(".hover-photos p").InnerTextAsync()).EndsWith("\n* Ogdenville", StringComparison.Ordinal),
            "with the place of birth on a line of its own below the name");
        await CheckAsync(async () => await all.EvaluateAllAsync<bool>("l => l.every(i => i.complete && i.naturalWidth > 0 && i.getBoundingClientRect().width >= 60"
            + " && i.getBoundingClientRect().bottom <= innerHeight && i.getBoundingClientRect().right <= innerWidth)"), "all of them fit into the window");
        await page.Mouse.MoveAsync(0, 0);
        await SettleAsync();
        await CheckAsync(async () => await page.Locator(".hover-text").CountAsync() == 0 && await all.CountAsync() == 0, "and hides it again");

        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Remove photo" }).First.ClickAsync();
        await SettleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Remove photo" }).First.ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await listed.CountAsync() == 0, "'Remove photo' takes each photo out of the list");
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator("img.portrait").CountAsync() == 0
            && (await page.APIRequest.GetAsync(new Uri(baseUrl, main!).ToString())).Status == 404, "removes the photos on Save");
    }

    /// <summary>Replaces the dialog of the browser: cancelled while <c>window.__cancel</c> is set, else it keeps the file in memory.</summary>
    private const string SaveDialog = """
        window.__cancel = false;
        window.__saved = null;
        window.showSaveFilePicker = async options => {
            if (window.__cancel)
                throw new DOMException('Cancelled', 'AbortError');
            const chunks = [];
            return {
                name: options.suggestedName,
                createWritable: async () => new WritableStream({
                    write(chunk) { chunks.push(chunk); },
                    async close() {
                        const bytes = new Uint8Array(await new Blob(chunks).arrayBuffer());
                        window.__saved = { name: options.suggestedName, data: btoa(Array.from(bytes, b => String.fromCharCode(b)).join('')) };
                    }
                })
            };
        };
        """;

    private async Task ExportAndImportAsync()
    {
        var oneDrive = Path.Combine(directory, "onedrive");
        var message = page.Locator(".header-message");
        await GoAsync("");
        var people = await page.Locator("table tbody tr").CountAsync();

        await page.EvaluateAsync("window.__cancel = true");
        await ExportAsync("Export JSON", "Folder …");
        await SettleAsync();
        await CheckAsync(async () => await message.CountAsync() == 0, "a cancelled save dialog leaves no message");
        await page.EvaluateAsync("window.__cancel = false");

        var files = new Dictionary<string, string>();
        foreach (var (export, extension) in new[] { ("Export GEDCOM", ".ged"), ("Export JSON", ".json"), ("Database backup", ".zip") })
        {
            await GoAsync("");
            await ExportAsync(export, "Folder …");
            await message.WaitForAsync();
            var name = await page.EvaluateAsync<string>("window.__saved.name");
            var data = Convert.FromBase64String(await page.EvaluateAsync<string>("window.__saved.data"));
            await CheckAsync(async () => name.EndsWith(extension, StringComparison.Ordinal) && data.Length > 0 && (await message.InnerTextAsync()).Contains(name, StringComparison.Ordinal),
                $"'{export}' saves {name} in the chosen folder ({data.Length} bytes)");
            files[extension] = Path.Combine(directory, name);
            await File.WriteAllBytesAsync(files[extension], data);

            await GoAsync("");
            await ExportAsync(export, "OneDrive");
            await message.WaitForAsync();
            var path = Path.Combine(oneDrive, "ahnenbaum" + extension);
            await CheckAsync(async () => File.Exists(path) && (await message.InnerTextAsync()).Contains(path, StringComparison.Ordinal), $"'{export}' saves {Path.GetFileName(path)} in OneDrive");
        }

        await GoAsync("");
        await page.RouteAsync("**/export/json", route => route.FulfillAsync(new() { Status = 500 }));
        await ExportAsync("Export JSON", "Folder …");
        await message.WaitForAsync();
        await CheckAsync(async () => (await message.InnerTextAsync()).Contains("could not be saved", StringComparison.Ordinal), "says when a file could not be saved");
        await page.UnrouteAsync("**/export/json");

        await GoAsync("");
        await page.EvaluateAsync("delete window.showSaveFilePicker");
        var download = await page.RunAndWaitForDownloadAsync(() => ExportAsync("Export JSON", "Folder …"));
        Check(download.SuggestedFilename.EndsWith(".json", StringComparison.Ordinal), "without such a dialog the file is downloaded");

        // Each time a person more than in the file, who is gone again afterwards.
        foreach (var (url, file, action) in new[] { ("import", files[".json"], "Replace all data"), ("restore", files[".zip"], "Restore") })
        {
            foreach (var fromFolder in new[] { true, false })
            {
                await NewPersonAsync("Extra", "Male");
                await GoAsync(url);
                if (fromFolder)
                {
                    await page.Locator("input[type=file]").SetInputFilesAsync(file);
                }
                else
                {
                    await page.GetByRole(AriaRole.Button, new() { Name = "From OneDrive" }).ClickAsync();
                }

                await page.Locator(".import-summary").WaitForAsync();
                await page.GetByRole(AriaRole.Button, new() { Name = action, Exact = true }).ClickAsync();
                await page.GetByRole(AriaRole.Link, new() { Name = "Show people" }).WaitForAsync();
                await GoAsync("");
                await CheckAsync(async () => await page.Locator("table tbody tr").CountAsync() == people, $"/{url} brings back the file from {(fromFolder ? "a folder" : "OneDrive")}");
            }
        }

        await GoAsync("restore");
        await page.Locator("input[type=file]").SetInputFilesAsync(files[".json"]);
        await page.Locator("p.error").WaitForAsync();
        await CheckAsync(async () => await page.Locator(".import-summary").CountAsync() == 0, "/restore refuses a file that is no backup");
    }

    private async Task ExportAsync(string export, string target)
    {
        await page.Locator("details.menu summary").First.ClickAsync();
        await SettleAsync();
        await page.GetByRole(AriaRole.Group, new() { Name = export }).GetByText(target).ClickAsync();
    }

    private async Task PhotoDropAsync(int ben)
    {
        var box = page.Locator(".photo-drop");
        var listed = page.Locator(".photo-list img.portrait-preview");
        var media = page.GetByRole(AriaRole.Tab, new() { Name = "Media" });

        await GoAsync($"person/{ben}/edit");
        await DragAsync("#tab-media", "dragover", "dated.jpg");
        await SettleAsync();
        await CheckAsync(async () => await media.GetAttributeAsync("aria-selected") == "true" && await box.IsVisibleAsync(), "photos held over the Media tab open it");

        await DragAsync(".photo-drop legend", "dragover", "dated.jpg");
        await CheckAsync(async () => await box.EvaluateAsync<bool>("b => b.classList.contains('drop-over')"), "the photo box is highlighted while photos are over it");
        Check(await DragAsync("h1", "drop", "dated.jpg"), "a drop next to the photo box does not leave the form");
        await SettleAsync();
        await CheckAsync(async () => await listed.CountAsync() == 0 && IsEditPage(), "and adds nothing");

        await DragAsync(".photo-drop legend", "drop", "dated.jpg", "undated.jpg");
        await page.Locator(".photo-warning").WaitForAsync();
        await CheckAsync(async () => await listed.CountAsync() == 1 && await page.Locator(".photo-warning").CountAsync() == 1
            && !await box.EvaluateAsync<bool>("b => b.classList.contains('drop-over')"), "dropped photos are taken like chosen ones");
        await page.GetByRole(AriaRole.Button, new() { Name = "Don't use it" }).ClickAsync();
        await SettleAsync();

        await DragAsync(".photo-drop input[type=file]", "drop", "dated.jpg");
        await SettleAsync();
        await CheckAsync(async () => await listed.CountAsync() == 2, "a second drop, on the file input itself, adds another one");

        await page.EvaluateAsync("document.querySelector('.photo-list img').dispatchEvent(new DragEvent('dragstart', { bubbles: true }))");
        await DragAsync(".photo-drop legend", "drop", "dated.jpg");
        await page.EvaluateAsync("document.dispatchEvent(new DragEvent('dragend'))");
        await SettleAsync();
        await CheckAsync(async () => await listed.CountAsync() == 2, "a picture of the page itself is not added again");
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator(".portrait-thumb").CountAsync() == 2, "saves the dropped photos");
    }

    private async Task LargePhotoAsync(int ben)
    {
        // A picture stays the same with bytes added at its end.
        var content = await File.ReadAllBytesAsync(Photo("dated.jpg"));
        var large = Path.Combine(directory, "large.jpg");
        var tooLarge = Path.Combine(directory, "too-large.jpg");
        await File.WriteAllBytesAsync(large, [.. content, .. new byte[10 * 1024 * 1024]]);
        await File.WriteAllBytesAsync(tooLarge, [.. content, .. new byte[20 * 1024 * 1024]]);
        var mark = page.Locator(".photo-large");

        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await page.Locator("input[type=file]").SetInputFilesAsync(large);
        await mark.WaitForAsync();
        await CheckAsync(async () => await mark.InnerTextAsync() == "⚠ 10.0 MB" && await page.Locator(".photo-large-note").IsVisibleAsync(), "takes a large photo with a warning");
        await page.Locator("input[type=file]").SetInputFilesAsync(tooLarge);
        await page.Locator(".photo-drop .validation-message").WaitForAsync();
        await CheckAsync(async () => await mark.CountAsync() == 1, "refuses a photo above 20 MB");
        await page.Locator(".photo-item").Last.GetByRole(AriaRole.Button, new() { Name = "Main photo, shown in the family tree" }).ClickAsync();
        await SettleAsync();
        await SaveAsync(ben);
        var saved = await page.APIRequest.GetAsync(new Uri(baseUrl, (await page.Locator("img.portrait").GetAttributeAsync("src"))!).ToString());
        await CheckAsync(async () => (await saved.BodyAsync()).Length == new FileInfo(large).Length, "saves the large photo");
        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await CheckAsync(async () => await page.Locator(".photo-item").CountAsync() == 3 && await mark.CountAsync() == 0, "does not warn again about a saved one");
    }

    /// <summary>Sends a drag event with these photos, as if they came from a folder. Returns whether the page kept the browser from handling it.</summary>
    private Task<bool> DragAsync(string target, string type, params string[] photos) =>
        page.EvaluateAsync<bool>("""
            ({ target, type, files }) => {
                const data = new DataTransfer();
                for (const file of files)
                    data.items.add(new File([Uint8Array.from(atob(file.content), c => c.charCodeAt(0))], file.name, { type: 'image/jpeg' }));
                return !document.querySelector(target).dispatchEvent(new DragEvent(type, { bubbles: true, cancelable: true, dataTransfer: data }));
            }
            """, new { target, type, files = photos.Select(p => new { name = p, content = Convert.ToBase64String(File.ReadAllBytes(Photo(p))) }).ToArray() });

    private async Task TabsAsync(int ben)
    {
        var details = page.GetByRole(AriaRole.Tab, new() { Name = "Details" });
        var notes = page.GetByRole(AriaRole.Group, new() { Name = "Notes" }).Locator("textarea");
        var place = Place("Place of birth");

        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await details.GetAttributeAsync("aria-selected") == "true" && await place.IsVisibleAsync() && !await notes.IsVisibleAsync(),
            "opens on the Details tab, without photos and notes");

        await TypeNewPlaceAsync("Place of birth", "Ogdenville");
        await MediaTabAsync();
        await CheckAsync(async () => await notes.IsVisibleAsync() && await page.Locator("input[type=file]").IsVisibleAsync() && !await place.IsVisibleAsync(),
            "the Media tab shows photos and notes instead");
        await notes.FillAsync("Made-up note");
        await details.ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await NewPlace("Place of birth").InputValueAsync() == "Ogdenville", "switching tabs keeps what was typed");

        await Field("First name 1").FillAsync("");
        await MediaTabAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await details.GetAttributeAsync("aria-selected") == "true" && IsEditPage(),
            "a missing first name switches back to the Details tab");

        await Field("First name 1").FillAsync("Ben");
        await SaveAsync(ben);
        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await CheckAsync(async () => await notes.InputValueAsync() == "Made-up note", "saves the notes typed on the Media tab");

        await details.ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await place.InputValueAsync() == "=Ogdenville" && await NewPlace("Place of birth").CountAsync() == 0,
            "a new place is saved and then chosen in the dropdown");
        await Place("Place of death").SelectOptionAsync(new SelectOptionValue { Label = "Ogdenville" });
        await SettleAsync();
        await SaveAsync(ben);
        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await Place("Place of death").InputValueAsync() == "=Ogdenville", "a place used before can be chosen for another field");
    }

    /// <summary>The assistant of the list of people, which asks where Anna and Ben were born.</summary>
    private async Task MissingPlacesAsync()
    {
        var ask = page.GetByRole(AriaRole.Button, new() { Name = "Ask for missing places" });
        var question = page.Locator(".missing-places .question");
        var save = page.Locator(".missing-places button[type=submit]");
        async Task<bool> AsksAsync(string text) => await question.CountAsync() == 1 && await question.TextContentAsync() == text;
        Task<bool> FocusedAsync(string tag) => page.EvaluateAsync<bool>("tag => document.activeElement?.closest('.missing-places') !== null && document.activeElement.tagName === tag", tag);

        await GoAsync("");
        await CheckAsync(async () => await ask.TextContentAsync() == "Ask for missing places (2)", "the list of people offers to ask for the 2 missing places");
        await ask.ClickAsync();
        await CheckAsync(async () => await AsksAsync("Where was Anna born?") && await save.IsDisabledAsync() && await FocusedAsync("SELECT"),
            "the assistant asks for the first one, with the focus on the dropdown");
        await page.Keyboard.PressAsync("Escape");
        await CheckAsync(async () => await question.CountAsync() == 0 && await ask.IsVisibleAsync(), "Escape closes the assistant");

        await ask.ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Skip" }).ClickAsync();
        await CheckAsync(() => AsksAsync("Where was Ben born?"), "'Skip' goes on with the next question");
        await Place("Place of birth").SelectOptionAsync("new");
        await CheckAsync(() => FocusedAsync("INPUT"), "'+ New place…' puts the focus on its text field");
        await NewPlace("Place of birth").FillAsync("Springfield");
        await SettleAsync();
        await page.Keyboard.PressAsync("Enter");
        await CheckAsync(async () => await page.GetByText("That was the last question.").IsVisibleAsync()
            && await page.Locator("tr", new() { HasTextString = "Ben" }).GetByText("Springfield").CountAsync() == 1,
            "Enter saves the answer, and the list shows it at once");
        await page.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();

        await CheckAsync(async () => await ask.TextContentAsync() == "Ask for missing places (1)", "the skipped question is still open");
        await ask.ClickAsync();
        await Place("Place of birth").SelectOptionAsync(new SelectOptionValue { Label = "Springfield" });
        await SettleAsync();
        await save.ClickAsync();
        await CheckAsync(async () => await page.Locator("td", new() { HasTextString = "Springfield" }).CountAsync() == 2, "the place typed before can be chosen for the next one");
        await page.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
        await CheckAsync(async () => await ask.CountAsync() == 0, "nothing is offered once no place is missing");

        await page.Locator(".undo-buttons .undo").ClickAsync();
        await CheckAsync(async () => await ask.CountAsync() == 1 && await ask.TextContentAsync() == "Ask for missing places (1)", "undo takes back an answer");
    }

    /// <summary>A save that is refused halfway stores nothing and keeps the input; and which addresses the app answers to.</summary>
    private async Task RefusedSaveAsync(int anna, int ben)
    {
        // A daughter of Ben and Anna.
        await GoAsync("person/new");
        await Field("First name 1").FillAsync("Clara");
        await page.GetByLabel("Father").SelectOptionAsync(Id(ben));
        await page.GetByLabel("Mother").SelectOptionAsync(Id(anna));
        await SettleAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.WaitForURLAsync(AnyPersonPage());

        // Ben cannot become a woman, as Clara has a mother: refused only after Ben and the new father were saved.
        await GoAsync($"person/{ben}/edit");
        await Field("Sex").SelectOptionAsync("Female");
        await page.GetByLabel("Father").SelectOptionAsync("new");
        var inline = page.Locator(".new-person");
        await inline.GetByLabel("First name 1").And(page.Locator("input")).FillAsync("Otto");
        await inline.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await inline.WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await page.Locator("button[type=submit]").First.ClickAsync();
        await CheckAsync(async () => await page.GetByText("A selected child already has a mother.").CountAsync() > 0 && IsEditPage(), "a sex that does not fit the children is refused");

        await Field("Sex").SelectOptionAsync("Male");
        await SettleAsync();
        await SaveAsync(ben);
        await GoAsync("");
        await CheckAsync(async () => await page.Locator("table tbody tr").CountAsync() == 4 && await page.Locator("table tbody tr td:first-child", new() { HasTextString = "Otto" }).CountAsync() == 1,
            "after a refused save the next one stores the new father once");
        await page.Locator(".undo-buttons .undo").ClickAsync();
        await CheckAsync(async () => await page.Locator("table tbody tr").CountAsync() == 3, "one undo takes the whole save back");

        var refused = await page.APIRequest.GetAsync(baseUrl.ToString(), new() { Headers = new Dictionary<string, string> { ["Host"] = "example.org" } });
        Check(refused.Status == 400, "another host name is refused");
        var redirect = await page.APIRequest.GetAsync(new Uri(baseUrl, "culture/set?culture=en&redirectUri=//example.org").ToString(), new() { MaxRedirects = 0 });
        Check(redirect.Status == 302 && redirect.Headers["location"] == "/", "the language picker leads to pages of the app only");
    }

    /// <summary>Save refuses while photos are read or a new person is typed in but not added, and never overwrites what was changed in another tab.</summary>
    private async Task NothingLostAsync(int anna, int ben)
    {
        var save = page.Locator("button[type=submit]").First;
        var error = page.Locator("p.error").First;

        // Large, so that it is still being read when Save is clicked.
        var large = Path.Combine(directory, "slow.jpg");
        await File.WriteAllBytesAsync(large, [.. await File.ReadAllBytesAsync(Photo("dated.jpg")), .. new byte[18 * 1024 * 1024]]);
        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await page.Locator("#panel-media input[type=file]").SetInputFilesAsync(large);
        await save.ClickAsync();
        await error.WaitForAsync();
        await CheckAsync(async () => (await error.InnerTextAsync()).StartsWith("Please wait until the photos are loaded", StringComparison.Ordinal) && IsEditPage(), "Save waits for a photo that is still loading");
        await page.Locator("#panel-media .photo-item").WaitForAsync();
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator("img.portrait").CountAsync() == 1, "and stores it afterwards");

        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Father").SelectOptionAsync("new");
        var inline = page.Locator(".new-person");
        await inline.GetByLabel("First name 1").And(page.Locator("input")).FillAsync("Otto");
        await SettleAsync();
        await save.ClickAsync();
        await error.WaitForAsync();
        await CheckAsync(async () => (await error.InnerTextAsync()).StartsWith("You have typed in a new person", StringComparison.Ordinal)
            && await inline.GetByLabel("First name 1").And(page.Locator("input")).InputValueAsync() == "Otto", "Save refuses while a new person is typed in but not added, and keeps the input");
        await inline.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await inline.WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await page.Locator("select[aria-label='+ Add spouse…']").SelectOptionAsync(Id(anna));
        await SettleAsync();
        await SaveAsync(ben);

        // Two forms open at the same time: Ben's here, that of his marriage and Anna's in another tab.
        await GoAsync($"person/{ben}/edit");
        var tab = await page.Context.NewPageAsync();
        tab.SetDefaultTimeout(10000);
        var other = new BrowserTest(tab, baseUrl, directory);
        await other.GoAsync($"person/{anna}");
        await tab.Locator("a[href^='marriage/']").First.ClickAsync();
        await tab.WaitForURLAsync(new Regex("/marriage/"));
        await other.ReadyAsync();
        var third = await page.Context.NewPageAsync();
        third.SetDefaultTimeout(10000);
        var anotherTab = new BrowserTest(third, baseUrl, directory);
        await anotherTab.GoAsync($"person/{anna}/edit");
        await third.GetByLabel("Date of marriage").FillAsync("12 May 1875");
        await anotherTab.SaveAsync(anna);

        await Field("Date of birth").FillAsync("1850");
        await save.ClickAsync();
        await error.WaitForAsync();
        await CheckAsync(async () => (await error.InnerTextAsync()).StartsWith("The data was changed in another window or tab", StringComparison.Ordinal)
            && await Field("Date of birth").InputValueAsync() == "1850" && IsEditPage(), "the person form does not overwrite what was changed in another tab");
        await tab.GetByLabel("Date of marriage").FillAsync("1890");
        await tab.Locator("button[type=submit]").First.ClickAsync();
        await tab.Locator("p.error").WaitForAsync();
        await CheckAsync(async () => (await tab.Locator("p.error").InnerTextAsync()).StartsWith("The data was changed in another window or tab", StringComparison.Ordinal), "neither does the marriage form");
        await anotherTab.GoAsync($"person/{anna}");
        await CheckAsync(async () => (await third.Locator(".spouse").InnerTextAsync()).Contains("married 12 May 1875", StringComparison.Ordinal), "the newer date of marriage is kept");

        await tab.CloseAsync();
        await third.CloseAsync();
        await GoAsync($"person/{ben}/edit");
        await Field("Date of birth").FillAsync("1850");
        await SaveAsync(ben);
        await CheckAsync(async () => await page.GetByText("1850").CountAsync() > 0 && (await page.Locator(".spouse").InnerTextAsync()).Contains("married 12 May 1875", StringComparison.Ordinal),
            "opened again, the form saves both");

        await TwoGroupFormsAsync(anna, ben);

        // A misspelled last name, corrected later.
        foreach (var name in new[] { "Deo", "Doe" })
        {
            await GoAsync($"person/{ben}/edit");
            await page.GetByLabel("Last name", new() { Exact = true }).SelectOptionAsync("new");
            await page.GetByPlaceholder("Type the new last name").First.FillAsync(name);
            await SettleAsync();
            await SaveAsync(ben);
        }

        await GoAsync($"person/{ben}/edit");
        var names = page.GetByLabel("Last name", new() { Exact = true }).Locator("option");
        await CheckAsync(async () => await names.GetByText("Doe", new() { Exact = true }).CountAsync() == 1 && await names.GetByText("Deo", new() { Exact = true }).CountAsync() == 0,
            "a last name nobody has any more is no longer offered");
    }

    /// <summary>A file the browser cannot read, a second new parent and a parent whose sex does not fit leave the form usable, with everything typed.</summary>
    private async Task KeepsFormAsync(int ben)
    {
        // As for a file that is only in the cloud, or was deleted after it was chosen.
        const string Unreadable = "window.__read = Blob.prototype.arrayBuffer; Blob.prototype.arrayBuffer = () => Promise.reject(new DOMException('gone', 'NotReadableError')); void 0";
        await GoAsync($"person/{ben}/edit");
        await Field("Date of birth").FillAsync("1850");
        await MediaTabAsync();
        await page.EvaluateAsync(Unreadable);
        await page.Locator("#panel-media input[type=file]").SetInputFilesAsync(Photo("dated.jpg"));
        await CheckAsync(async () => await page.Locator("#panel-media .validation-message").GetByText("The file could not be read.").CountAsync() == 1,
            "says when a photo could not be read");
        await page.EvaluateAsync("Blob.prototype.arrayBuffer = window.__read; void 0");
        await page.Locator("#panel-media input[type=file]").SetInputFilesAsync(Photo("dated.jpg"));
        await CheckAsync(async () => await page.Locator("#panel-media .photo-item").CountAsync() == 1 && await Field("Date of birth").InputValueAsync() == "1850",
            "the form goes on afterwards, with what was typed before");

        foreach (var url in new[] { "import", "restore" })
        {
            await GoAsync(url);
            await page.EvaluateAsync(Unreadable);
            await page.Locator("input[type=file]").SetInputFilesAsync(Photo("dated.jpg"));
            await CheckAsync(async () => await page.Locator("p.error").GetByText("could not be read.").CountAsync() == 1, $"/{url} says when the file could not be read");
        }

        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Father").SelectOptionAsync("new");
        var father = page.Locator(".new-person", new() { HasText = "New father" });
        await father.GetByLabel("First name 1").And(page.Locator("input")).FillAsync("Otto");
        await page.GetByLabel("Mother").SelectOptionAsync("new");
        var mother = page.Locator(".new-person", new() { HasText = "New mother" });
        await mother.GetByLabel("First name 1").And(page.Locator("input")).FillAsync("Ida");
        await SettleAsync();
        await CheckAsync(async () => await father.CountAsync() == 1 && await father.GetByLabel("First name 1").And(page.Locator("input")).InputValueAsync() == "Otto",
            "typing in a new mother keeps the new father typed in before");
        await mother.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await mother.WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await CheckAsync(async () => await page.GetByLabel("Father").InputValueAsync() == "new", "the father is still shown as a new person after adding the mother");
        await father.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
        await father.WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator("table tbody").GetByText("Otto").CountAsync() == 1 && await page.Locator("table tbody").GetByText("Ida").CountAsync() == 1,
            "both new parents are saved");

        // Only an import can bring a father recorded as female; the form has to show him, so that he can be removed.
        var file = Path.Combine(directory, "female-father.json");
        await File.WriteAllTextAsync(file, """{"format":"ahnenbaum","version":8,"exportedAt":"2026-01-01T00:00:00Z","people":[{"firstNames":["Kim"],"father":{"firstNames":["Fay"],"sex":"Female"}}]}""");
        await GoAsync("import");
        await page.Locator("input[type=file]").SetInputFilesAsync(file);
        await page.GetByRole(AriaRole.Button, new() { Name = "Replace all data" }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Show people" }).WaitForAsync();
        await GoAsync("");
        await page.Locator(".contradictions a").First.ClickAsync();
        await page.WaitForURLAsync(new Regex("/edit$"));
        await ReadyAsync();
        await CheckAsync(async () => (await page.GetByLabel("Father").Locator("option:checked").InnerTextAsync()).Contains("Fay", StringComparison.Ordinal),
            "a father recorded as female is shown in the form");
        await page.GetByLabel("Father").SelectOptionAsync("");
        await SettleAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await GoAsync("");
        await CheckAsync(async () => await page.Locator(".contradictions").CountAsync() == 0, "and can be removed there");
    }

    private async Task TwoGroupFormsAsync(int anna, int ben)
    {
        var add = "select[aria-label='+ Add member…']";
        await GoAsync("groups/new");
        await Field("Name").FillAsync("Kids");
        await page.Locator(add).SelectOptionAsync(Id(anna));
        await SettleAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.WaitForURLAsync(new Regex("/groups$"));
        var edit = await page.Locator("a[href^='groups/'][href$='/edit']").First.GetAttributeAsync("href");

        await GoAsync(edit!);
        var tab = await page.Context.NewPageAsync();
        tab.SetDefaultTimeout(10000);
        var other = new BrowserTest(tab, baseUrl, directory);
        await other.GoAsync(edit!);
        await tab.Locator(add).SelectOptionAsync(Id(ben));
        await other.SettleAsync();
        await tab.Locator("button[type=submit]").First.ClickAsync();
        await tab.WaitForURLAsync(new Regex("/groups$"));
        await tab.CloseAsync();

        await Field("Name").FillAsync("Grandchildren");
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.Locator("p.error").First.WaitForAsync();
        await CheckAsync(async () => (await page.Locator("p.error").First.InnerTextAsync()).StartsWith("The data was changed in another window or tab", StringComparison.Ordinal)
            && await Field("Name").InputValueAsync() == "Grandchildren", "the group form does not overwrite what was changed in another tab");
        await GoAsync(edit!);
        await CheckAsync(async () => await Field("Name").InputValueAsync() == "Kids" && await page.Locator("form").GetByText("Ben").CountAsync() > 0, "the new member is kept");
    }

    /// <summary>The map of the family view, with Ben and his mother Anna. The places come from <see cref="FakeMapService"/>.</summary>
    private async Task MapAsync(int anna, int ben)
    {
        var markers = page.Locator(".map-place");
        var view = page.Locator(".view-switch");

        await GoAsync($"person/{anna}/edit");
        await TypeNewPlaceAsync("Place of birth", "Springfield");
        await SaveAsync(anna);
        await GoAsync($"person/{ben}/edit");
        await TypeNewPlaceAsync("Place of birth", "Ogdenville");
        await page.GetByLabel("Mother").SelectOptionAsync(Id(anna));
        await SettleAsync();
        await SaveAsync(ben);

        await GoAsync($"family/{ben}");
        await view.ClickAsync();
        await CheckAsync(async () => await markers.CountAsync() == 2 && await page.Locator(".family-map path.leaflet-interactive").CountAsync() == 0 && await page.Locator(".graph-card").CountAsync() == 0,
            "the map shows both places of birth, without a line between them, instead of the tree");
        await CheckAsync(async () => await page.EvaluateAsync<bool>("""
            () => {
                const box = document.querySelector('.family-map').getBoundingClientRect();
                const inside = [...document.querySelectorAll('.map-place')].every(m => {
                    const r = m.getBoundingClientRect();
                    return r.left >= box.left && r.right <= box.right && r.top >= box.top && r.bottom <= box.bottom;
                });
                return inside && box.height >= 320 && document.documentElement.scrollWidth <= innerWidth;
            }
            """), "both are in view");

        await page.Locator(".map-place[title=Springfield]").ClickAsync();
        await page.Locator(".map-popup a", new() { HasTextString = "Anna" }).ClickAsync();
        await CheckAsync(() => Task.FromResult(PersonPage(anna).IsMatch(page.Url)), "a click on a person in the list of a place opens their page");

        // The map does not depend on the person selected in the tree, nor on whom the tree shows.
        await GoAsync($"family/{anna}");
        await view.ClickAsync();
        await page.Locator(".view-options select").SelectOptionAsync("Ancestors");
        await CheckAsync(async () => await page.Locator(".graph-card").CountAsync() == 1, "the tree shows only the ancestors of the mother");
        await view.ClickAsync();
        await CheckAsync(async () => await markers.CountAsync() == 2, "the map still shows everyone");
        await CheckAsync(async () => await page.Locator("h1").InnerTextAsync() == "Map" && await page.Locator("main a[href^='person/'], .view-options select").CountAsync() == 0,
            "the map names no selected person and has no filter that depends on one");
        await view.ClickAsync();
        await page.Locator(".view-options select").SelectOptionAsync("Everyone");
        await view.ClickAsync();
        await OptionsSavedAsync("map");
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await markers.CountAsync() == 2, "the map stays when the page is loaded again");

        await GoAsync($"person/{anna}/edit");
        await Place("Place of death").SelectOptionAsync(new SelectOptionValue { Label = "Ogdenville" });
        await SettleAsync();
        await SaveAsync(anna);
        await GoAsync($"family/{anna}");
        var (births, deaths) = (page.GetByLabel("Births", new() { Exact = true }), page.GetByLabel("Deaths", new() { Exact = true }));
        var ogdenville = page.Locator(".map-place[title=Ogdenville]");
        await CheckAsync(async () => await ogdenville.TextContentAsync() == "2", "the map counts births and deaths");
        await births.UncheckAsync();
        await CheckAsync(async () => await markers.CountAsync() == 1 && await ogdenville.TextContentAsync() == "1", "without 'Births' only the place of death is left");
        await OptionsSavedAsync("map.births-hidden");
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => !await births.IsCheckedAsync() && await markers.CountAsync() == 1, "the choice stays when the page is loaded again");
        await deaths.UncheckAsync();
        await CheckAsync(async () => await markers.CountAsync() == 0 && await page.GetByText("None of the chosen places are recorded for these people.").IsVisibleAsync(), "without 'Deaths' too the map is empty and says so");
        await births.CheckAsync();
        await CheckAsync(async () => await markers.CountAsync() == 2, "'Births' brings them back");
        await OptionsSavedAsync("map.deaths-hidden");

        await GoAsync($"person/{ben}/edit");
        await TypeNewPlaceAsync("Place of birth", "Nowhere");
        await SaveAsync(ben);
        await GoAsync($"family/{ben}");
        await CheckAsync(async () => await markers.CountAsync() == 1 && await page.Locator(".map-places li", new() { HasTextString = "Nowhere" }).GetByText("place not found").CountAsync() == 1,
            "a place that is not found is listed below the map");
        var set = page.GetByRole(AriaRole.Button, new() { Name = "Set position" });
        await set.ClickAsync();
        await CheckAsync(async () => await page.GetByText("Click on the map where Nowhere is.").IsVisibleAsync(), "'Set position' asks for a click on the map");
        await page.Keyboard.PressAsync("Escape");
        await CheckAsync(async () => await page.GetByText("Click on the map where Nowhere is.").CountAsync() == 0 && await markers.CountAsync() == 1, "Escape leaves it as it is");
        await set.ClickAsync();
        await SettleAsync();
        await page.Locator(".family-map").ClickAsync(new() { Position = new() { X = 200, Y = 100 } });
        await CheckAsync(async () => await markers.CountAsync() == 2 && await set.CountAsync() == 0, "the click puts the place there");
        await page.Locator(".undo-buttons .undo").ClickAsync();
        await CheckAsync(async () => await markers.CountAsync() == 1 && await set.CountAsync() == 1, "undo takes that back");

        await view.ClickAsync();
        await CheckAsync(async () => await page.Locator(".graph-card").CountAsync() == 2 && await page.Locator(".family-map").CountAsync() == 0, "the same button brings the tree back");
    }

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
        output.Append(ok ? "PASS  " : "FAIL  ").AppendLine(what);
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

    /// <summary>Waits until the choices of the family view are in their cookie, so that they are still there after the page is loaded again.</summary>
    private async Task OptionsSavedAsync(string options) =>
        await page.WaitForFunctionAsync("options => document.cookie.split('; ').includes('ahnenbaum.family=' + options)", options);

    private Task<int> AskedAsync() => page.EvaluateAsync<int>("window.__asked");

    private bool IsEditPage() => page.Url.EndsWith("/edit", StringComparison.Ordinal);

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static Regex PersonPage(int id) => new($"/person/{id}$");

    private static string Photo(string name) => Path.Combine(AppContext.BaseDirectory, "Photos", name);

    [GeneratedRegex(@"/person/(\d+)$")]
    private static partial Regex AnyPersonPage();
}
