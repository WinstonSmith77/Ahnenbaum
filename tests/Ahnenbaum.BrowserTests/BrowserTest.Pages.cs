using System.Globalization;
using Microsoft.Playwright;

namespace Ahnenbaum.BrowserTests;

/// <summary>What is on every page or beside the forms: language, list of people, zoom and print, undo, deletion, and addresses that do not exist.</summary>
public sealed partial class BrowserTest
{
    private async Task LanguageAsync(int ben)
    {
        async Task ChooseAsync(string culture)
        {
            await page.Locator(".language summary").ClickAsync();
            await page.Locator($".language button[lang={culture}]").ClickAsync();
            await page.WaitForFunctionAsync("culture => document.documentElement.lang === culture", culture);
            await ReadyAsync();
        }

        var help = page.Locator(".header .help a");
        async Task CheckGuideAsync(string file)
        {
            await CheckAsync(async () => await help.GetAttributeAsync("href") == file, $"it opens {file}");
            var guide = await page.APIRequest.GetAsync(new Uri(baseUrl, file).ToString());
            Check(guide.Headers["content-type"] == "application/pdf" && !guide.Headers.ContainsKey("content-disposition") && (await guide.BodyAsync()).AsSpan().StartsWith("%PDF"u8),
                $"{file} is shown by the browser and not downloaded");
        }

        await GoAsync("");
        Check(await help.InnerTextAsync() == "Help", "the button 'Help' is there in English too");
        await CheckGuideAsync("Guide.pdf");
        await ChooseAsync("de");
        await CheckAsync(async () => await page.Locator("h1").InnerTextAsync() == "Personen", "the language picker shows the page in German");
        await CheckAsync(async () => await help.InnerTextAsync() == "Hilfe" && await help.GetAttributeAsync("target") == "_blank", "with the button 'Hilfe', which opens a tab of its own");
        await CheckAsync(async () => await page.EvaluateAsync<bool>("(h => Math.abs(h('.style-picker').left - h('.help').right) < 30 && h('.help').left > innerWidth / 2)(s => document.querySelector('.header ' + s).getBoundingClientRect())"),
            "at the right, next to the menu for the style");
        await CheckGuideAsync("Anleitung.pdf");
        // The longest texts with the widest letters, right above and below the width where the title bar gets a second line (app.css).
        await page.EvaluateAsync("document.documentElement.dataset.style = 'gothic'");
        foreach (var width in new[] { 1000, 1200, 1201 })
        {
            await page.SetViewportSizeAsync(width, 720);
            await SettleAsync();
            Check(await page.EvaluateAsync<bool>("(h => h.scrollWidth <= h.clientWidth && [...h.querySelectorAll('nav a, summary, .brand, .version')].every(e => e.getClientRects().length === 1))(document.querySelector('.header'))"),
                $"the German title bar fits into a window {width} pixels wide");
        }

        await page.EvaluateAsync("document.documentElement.dataset.style = 'standard'");
        await page.SetViewportSizeAsync(1280, 720);
        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Geburtsdatum", new() { Exact = true }).And(page.Locator("input")).FillAsync("um 1850");
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator(".facts").GetByText("um 1850").CountAsync() == 1, "the choice stays, and dates are typed and shown in German");
        await ChooseAsync("da");
        await CheckAsync(async () => page.Url.EndsWith($"/person/{ben}", StringComparison.Ordinal) && await page.Locator(".facts").GetByText("omkring 1850").CountAsync() == 1,
            "another language keeps the page and shows the same date in Danish");
        Check(await help.InnerTextAsync() == "Hjælp", "the button for the guide is there in Danish too");
        await CheckGuideAsync("Vejledning.pdf");
        await ChooseAsync("en");
        await CheckAsync(async () => await page.Locator(".facts").GetByText("about 1850").CountAsync() == 1, "and English is back");
    }

    private async Task SearchAsync(int anna, int ben)
    {
        await GoAsync($"person/{anna}/edit");
        await TypeNewPlaceAsync("Place of birth", "Ogdenville");
        await SaveAsync(anna);
        await GoAsync("");
        var search = page.Locator("input.search");
        var rows = page.Locator("table tbody tr");
        foreach (var (typed, id) in new[] { ("be", ben), ("OGDEN", anna) })
        {
            await search.FillAsync(typed);
            await CheckAsync(async () => await rows.CountAsync() == 1 && await rows.Locator($"a[href='person/{id}']").CountAsync() == 1 && await page.GetByText("1 of 2 people").CountAsync() == 1,
                $"searching for '{typed}' leaves the one person whose name or place has it");
        }

        await search.FillAsync("nobody");
        await CheckAsync(async () => await rows.CountAsync() == 0, "a search can find nobody");
        await search.FillAsync("");
        await CheckAsync(async () => await rows.CountAsync() == 2, "an empty search shows everyone");

        Check(await page.Locator(".frequent-names").CountAsync() == 0, "without last names there are no buttons for them");
        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Last name", new() { Exact = true }).SelectOptionAsync("new");
        await page.GetByPlaceholder("Type the new last name").First.FillAsync("Miller");
        await SettleAsync();
        await SaveAsync(ben);
        await GoAsync("");
        var miller = page.GetByRole(AriaRole.Group, new() { Name = "Most frequent last names" }).GetByRole(AriaRole.Button, new() { Name = "Miller" });
        await miller.ClickAsync();
        await CheckAsync(async () => await rows.CountAsync() == 1 && await rows.Locator($"a[href='person/{ben}']").CountAsync() == 1
            && await search.InputValueAsync() == "Miller" && await miller.GetAttributeAsync("aria-pressed") == "true", "the button of a last name searches for it");
        await miller.ClickAsync();
        await CheckAsync(async () => await rows.CountAsync() == 2 && string.IsNullOrEmpty(await search.InputValueAsync()), "another click shows everyone again");

        // Miller is more frequent, although Baker comes first in the alphabet. Only birth names, as the checks after this one expect the name "Anna".
        await GoAsync($"person/{anna}/edit");
        await page.GetByLabel("Birth name", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Label = "Miller" });
        await SettleAsync();
        await SaveAsync(anna);
        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Birth name", new() { Exact = true }).SelectOptionAsync("new");
        await page.GetByPlaceholder("Type the new last name").First.FillAsync("Baker");
        await SettleAsync();
        await SaveAsync(ben);
        await GoAsync("");
        await CheckAsync(async () => (await page.Locator(".frequent-names button").AllInnerTextsAsync()).SequenceEqual(["Miller (2)", "Baker (1)"]), "the buttons start with the most frequent name and show how many people have it");
        await miller.ClickAsync();
        await CheckAsync(async () => await rows.CountAsync() == 2 && await miller.GetAttributeAsync("aria-pressed") == "true", "a button also finds those who had the name at birth");
        await search.PressAsync("End");
        await search.PressAsync("Backspace");
        await CheckAsync(async () => await search.InputValueAsync() == "Mille" && await miller.GetAttributeAsync("aria-pressed") == "false", "the button is no longer chosen when the text is changed");
        await search.PressSequentiallyAsync("r");
        await CheckAsync(async () => await miller.GetAttributeAsync("aria-pressed") == "true", "and is chosen again when its name is typed");
        await search.FillAsync("bake");
        await CheckAsync(async () => await rows.CountAsync() == 1 && await rows.Locator($"a[href='person/{ben}']").CountAsync() == 1, "and so does typing it");

        var male = page.GetByRole(AriaRole.Group, new() { Name = "Sex" }).GetByRole(AriaRole.Button, new() { Name = "♂ male" });
        var female = page.GetByRole(AriaRole.Group, new() { Name = "Sex" }).GetByRole(AriaRole.Button, new() { Name = "♀ female" });
        await search.FillAsync("");
        foreach (var (button, other, id, word) in new[] { (male, female, ben, "male"), (female, male, anna, "female") })
        {
            await button.ClickAsync();
            await CheckAsync(async () => await rows.CountAsync() == 1 && await rows.Locator($"a[href='person/{id}']").CountAsync() == 1 && await search.InputValueAsync() == word
                && await button.GetAttributeAsync("aria-pressed") == "true" && await other.GetAttributeAsync("aria-pressed") == "false", $"the button for {word} writes that into the search and lists only them");
        }

        await miller.ClickAsync();
        await CheckAsync(async () => await search.InputValueAsync() == "female Miller" && await rows.CountAsync() == 1 && await female.GetAttributeAsync("aria-pressed") == "true"
            && await miller.GetAttributeAsync("aria-pressed") == "true", "sex and last name can be chosen together");
        await female.ClickAsync();
        await CheckAsync(async () => await search.InputValueAsync() == "Miller" && await rows.CountAsync() == 2 && await female.GetAttributeAsync("aria-pressed") == "false", "another click takes only the sex out of the search");
        await search.FillAsync("MALE bake");
        await CheckAsync(async () => await male.GetAttributeAsync("aria-pressed") == "true" && await rows.CountAsync() == 1 && await rows.Locator($"a[href='person/{ben}']").CountAsync() == 1,
            "typing the word chooses the button");
        await search.FillAsync("mal");
        await CheckAsync(async () => await male.GetAttributeAsync("aria-pressed") == "false" && await rows.CountAsync() == 0, "part of the word does not");

        var place = page.GetByRole(AriaRole.Group, new() { Name = "Most frequent places" }).GetByRole(AriaRole.Button, new() { Name = "Ogdenville (1)" });
        await search.FillAsync("female Miller");
        await place.ClickAsync();
        await CheckAsync(async () => await search.InputValueAsync() == "female Ogdenville" && await rows.CountAsync() == 1 && await rows.Locator($"a[href='person/{anna}']").CountAsync() == 1
            && await place.GetAttributeAsync("aria-pressed") == "true" && await miller.GetAttributeAsync("aria-pressed") == "false", "the button of a place searches for it instead of the name and keeps the sex");
        await place.ClickAsync();
        await CheckAsync(async () => await search.InputValueAsync() == "female" && await place.GetAttributeAsync("aria-pressed") == "false", "another click takes the place out again");
        Check((await place.BoundingBoxAsync())!.Y > (await miller.BoundingBoxAsync())!.Y + 10, "the places are in a row below the names");
    }

    /// <summary>Zoom, printing and the names of the relationships in the family tree of Ben and his wife Anna.</summary>
    private async Task TreeToolsAsync(int anna, int ben)
    {
        await GoAsync($"person/{ben}/edit");
        await page.Locator("select[aria-label='+ Add spouse…']").SelectOptionAsync(Id(anna));
        await SettleAsync();
        await SaveAsync(ben);

        await GoAsync($"family/{ben}");
        await page.GetByLabel("Relationship", new() { Exact = true }).CheckAsync();
        await CheckAsync(async () => await page.Locator($".graph-card[data-edit-url='person/{anna}/edit'] .relation").CountAsync() == 1
            && (await page.Locator($".graph-card[data-edit-url='person/{anna}/edit'] .relation").InnerTextAsync()).Contains("Wife", StringComparison.Ordinal), "'Relationship' names it on the cards");
        await page.GetByLabel("Relationship", new() { Exact = true }).UncheckAsync();
        await CheckAsync(async () => await page.Locator(".relation").CountAsync() == 0
            && await page.Locator($".graph-card[data-edit-url='person/{anna}/edit'][data-hover*='Relationship: Wife']").CountAsync() == 1
            && await page.Locator(".graph-card.root:not([data-hover*='Relationship:'])").CountAsync() == 1,
            "the hover text names it also without that, but not for the selected person");

        async Task<double> ZoomAsync() => double.Parse(await page.EvaluateAsync<string>("document.documentElement.style.getPropertyValue('--zoom-family')"), CultureInfo.InvariantCulture);
        var fitted = await ZoomAsync();
        await CheckAsync(() => page.EvaluateAsync<bool>("(a => a.scrollWidth <= a.clientWidth && a.scrollHeight <= a.clientHeight)(document.querySelector('.graph-scroll'))"),
            $"a tree opens fitted into the window ({fitted})");
        await page.Locator("[data-zoom=reset]").ClickAsync();
        await CheckAsync(async () => await ZoomAsync() == 1, "a click on the level sets it to 100%");
        await page.Locator("[data-zoom=in]").ClickAsync();
        await page.Locator("[data-zoom=in]").ClickAsync();
        await CheckAsync(async () => await ZoomAsync() == 1.25, "+ zooms in step by step");
        await page.Locator("[data-zoom=out]").ClickAsync();
        await CheckAsync(async () => await ZoomAsync() == 1.1, "− zooms out");

        // Enlarged so that it can be scrolled: the point below the mouse must stay there.
        for (var i = 0; i < 12; i++)
        {
            await page.Locator("[data-zoom=in]").ClickAsync();
        }

        await CheckAsync(async () => await ZoomAsync() == 2.5, "up to 250%");
        // So small that the tree of two cards can be scrolled, and not at its edges, where it could not follow the mouse.
        await page.SetViewportSizeAsync(700, 600);
        await page.EvaluateAsync("(a => { a.scrollLeft = 200; a.scrollTop = 60; })(document.querySelector('.graph-scroll'))");
        var area = (await page.Locator(".graph-scroll").BoundingBoxAsync())!;
        var (x, y) = (area.X + area.Width / 2, area.Y + area.Height / 2);
        // Where in the tree, at 100%, the mouse is.
        Task<double[]> BelowMouseAsync() => page.EvaluateAsync<double[]>("""
            ([x, y]) => {
                const area = document.querySelector('.graph-scroll'), box = area.getBoundingClientRect();
                const zoom = parseFloat(document.documentElement.style.getPropertyValue('--zoom-family'));
                return [(area.scrollLeft + x - box.left) / zoom, (area.scrollTop + y - box.top) / zoom];
            }
            """, new[] { x, y });
        var before = await BelowMouseAsync();
        await page.Mouse.MoveAsync(x, y);
        await page.Keyboard.DownAsync("Control");
        await page.Mouse.WheelAsync(0, 100);
        await CheckAsync(async () => await ZoomAsync() is > 1.5 and < 2.5, "Ctrl and the mouse wheel zoom too");
        await page.Keyboard.UpAsync("Control");
        var after = await BelowMouseAsync();
        Check(Math.Abs(before[0] - after[0]) < 3 && Math.Abs(before[1] - after[1]) < 3,
            string.Create(CultureInfo.InvariantCulture, $"around the mouse ({before[0]:0}, {before[1]:0} → {after[0]:0}, {after[1]:0})"));
        await PanAsync(anna, ben);
        await page.Mouse.MoveAsync(0, 0);
        await page.SetViewportSizeAsync(1280, 720);
        await page.Locator("[data-zoom=fit]").ClickAsync();
        await CheckAsync(async () => await ZoomAsync() == fitted, "'Fit' shows the whole tree again");

        // The dialog of the browser is replaced by what it does before and after.
        await page.EvaluateAsync("""
            window.print = () => {
                const scale = () => document.querySelector('.graph').style.getPropertyValue('--print-scale');
                dispatchEvent(new Event('beforeprint'));
                window.__printed = scale();
                dispatchEvent(new Event('afterprint'));
                window.__afterwards = scale();
            }; void 0
            """);
        await page.GetByRole(AriaRole.Button, new() { Name = "Print" }).ClickAsync();
        await CheckAsync(() => page.EvaluateAsync<bool>("parseFloat(window.__printed) > 0 && parseFloat(window.__printed) <= 1 && window.__afterwards === ''"),
            "'Print' scales the tree to the width of the page, and only for printing");
        await page.EmulateMediaAsync(new() { Media = Media.Print });
        await CheckAsync(async () => await page.Locator(".graph-card").First.IsVisibleAsync() && !await page.Locator("header.header").IsVisibleAsync()
            && !await page.Locator(".zoom").IsVisibleAsync() && await page.GetByText("Printed on").IsVisibleAsync(), "the printed page has the tree and the date, but no buttons");
        await page.EvaluateAsync("document.documentElement.dataset.style = 'gothic'; void 0");
        await CheckAsync(() => page.EvaluateAsync<bool>("""
            () => {
                const [content, tree] = ['.content', '.graph-scroll'].map(s => getComputedStyle(document.querySelector(s)));
                return content.paddingTop === '0px' && tree.borderTopWidth === '0px' && tree.backgroundImage === 'none';
            }
            """), "in the style 'Gothic' too it has no frame and no space around the tree");
        await page.EvaluateAsync("document.documentElement.dataset.style = 'rainbow'; void 0");
        await CheckAsync(() => page.EvaluateAsync<bool>("""
            () => {
                const [title, tree] = ['h1', '.graph-scroll'].map(s => getComputedStyle(document.querySelector(s)));
                return title.color !== 'rgba(0, 0, 0, 0)' && tree.borderTopWidth === '0px' && tree.backgroundImage === 'none';
            }
            """), "in the style 'Rainbow' the title can be read on paper, and the tree has no frame");
        await page.EvaluateAsync("document.documentElement.dataset.style = 'standard'; void 0");
        await page.EmulateMediaAsync(new() { Media = Media.Screen });

        var statistics = page.Locator(".statistics");
        await CheckAsync(async () => await statistics.CountAsync() == 0, "without a date of marriage nothing is said about the longest one");
        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Date of marriage").FillAsync("1 May 1990");
        await page.GetByLabel("Divorced").CheckAsync();
        await SettleAsync();
        await page.GetByLabel("Date of divorce").FillAsync("1 June 1999");
        await SaveAsync(ben);
        await GoAsync($"family/{ben}");
        await CheckAsync(async () => await statistics.InnerTextAsync() is "Longest marriage: Ben Miller & Anna (9 years)" or "Longest marriage: Anna & Ben Miller (9 years)", "a line below the tree names the longest marriage");
        await CheckAsync(async () => (await page.Locator(".ring").GetAttributeAsync("data-hover"))!.StartsWith("married 1 May 1990, divorced 1 June 1999\nMarried for 9 years\n", StringComparison.Ordinal), "the hover text of the rings tells how long they were married");
        await page.GetByLabel("Which people are shown").SelectOptionAsync("Ancestors");
        await CheckAsync(async () => await page.Locator(".graph-card").CountAsync() == 1 && await statistics.CountAsync() == 1, "also if the view leaves out the spouse");
        await page.GetByLabel("Which people are shown").SelectOptionAsync("Everyone");
        await OptionsSavedAsync("");

        await GoAsync($"person/{anna}/edit");
        await page.GetByLabel("Date of birth").First.FillAsync("1 May 1935");
        await page.GetByLabel("Date of death").First.FillAsync("1 May 2000");
        await SaveAsync(anna);
        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Divorced").UncheckAsync();
        await page.GetByLabel("Date of death").First.FillAsync("");
        await page.GetByLabel("Date of birth").First.FillAsync($"1 January {DateTime.Today.Year - 50}");
        await SaveAsync(ben);
        await GoAsync($"family/{ben}");
        await CheckAsync(async () => await statistics.GetByText("men: Ben Miller (50 years)").CountAsync() == 1, "the longest life span is also that of a living man, without a †");
        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Date of birth").First.FillAsync("1 May 1930");
        await page.GetByLabel("Date of death").First.FillAsync("2 May 2010");
        await SaveAsync(ben);
        await GoAsync($"family/{ben}");
        await CheckAsync(async () => await statistics.GetByText("Longest life span of the men: Ben Miller † (80 years)").CountAsync() == 1
            && await statistics.GetByText("Longest life span of the women: Anna").CountAsync() == 1, "the line tells which man and which woman lived longest, and marks the dead");
        var glasses = page.Locator(".golden-years");
        await CheckAsync(async () => await glasses.CountAsync() == 0, "the 'Ten Golden Years' are off at first");
        await page.Locator(".look-menu summary").ClickAsync();
        await page.GetByLabel("Ten Golden Years").CheckAsync();
        await CheckAsync(async () => await glasses.CountAsync() == 1 && await page.Locator(".graph-card.root .golden-years").EvaluateAsync<bool>("i => i.src.endsWith('/beer.svg') && i.naturalWidth > 0"),
            "then a beer marks the man who outlived his wife by ten years");
        await OptionsSavedAsync("golden-years");
        await page.GetByLabel("Ten Golden Years").UncheckAsync();
        await OptionsSavedAsync("");
    }

    /// <summary>Dragging the enlarged tree with the mouse, which starts on a card here: it must not open the person, but a click still does.</summary>
    private async Task PanAsync(int anna, int ben)
    {
        Task<double> ScrolledAsync() => page.EvaluateAsync<double>("document.querySelector('.graph-scroll').scrollLeft");
        var address = page.Url;
        await page.EvaluateAsync("document.querySelector('.graph-scroll').scrollLeft = 0");
        var card = page.Locator(".graph-card").First;
        foreach (var candidate in await page.Locator(".graph-card").AllAsync())
        {
            card = (await candidate.BoundingBoxAsync())!.X < (await card.BoundingBoxAsync())!.X ? candidate : card;
        }

        var box = (await card.BoundingBoxAsync())!;
        var (x, y) = (box.X + box.Width - 30, box.Y + box.Height / 2);
        await page.Mouse.MoveAsync(x, y);
        await CheckAsync(() => page.EvaluateAsync<bool>("document.querySelector('.graph-scroll').classList.contains('can-pan')"), "a tree larger than its window shows that it can be dragged");
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x - 120, y, new() { Steps = 6 });
        var scrolled = await ScrolledAsync();
        Check(Math.Abs(scrolled - 120) < 2, string.Create(CultureInfo.InvariantCulture, $"it follows the mouse ({scrolled:0} px)"));
        await page.Mouse.UpAsync();
        // Longer than tree-clicks.js waits for a second click.
        await page.WaitForTimeoutAsync(500);
        Check(page.Url == address && !await page.EvaluateAsync<bool>("document.querySelector('.graph-scroll').classList.contains('panning')"), "and opens nobody when it is let go");
        await page.Mouse.MoveAsync(x, y);
        Check(await ScrolledAsync() == scrolled, "it stays there afterwards");

        await page.Locator($".graph-card[data-edit-url='person/{anna}/edit']").ClickAsync();
        await CheckAsync(() => Task.FromResult(page.Url.EndsWith($"/family/{anna}", StringComparison.Ordinal)), "a click on a card still selects the person");
        await GoAsync($"family/{ben}");
    }

    private async Task DeleteAndUndoAsync(int anna, int ben)
    {
        var rows = page.Locator("table tbody tr");
        var toast = page.Locator(".toast");
        var delete = page.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).First;

        await GoAsync($"person/{anna}/edit");
        await delete.ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "No", Exact = true }).ClickAsync();
        await CheckAsync(async () => await delete.IsVisibleAsync() && IsEditPage(), "Delete asks first, and 'No' deletes nothing");
        await delete.ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Yes, delete" }).ClickAsync();
        await page.WaitForFunctionAsync("!location.pathname.endsWith('/edit')");
        await GoAsync("");
        await CheckAsync(async () => await rows.CountAsync() == 1, "'Yes, delete' deletes the person");

        await page.Locator("input.search").FillAsync("be");
        await page.Keyboard.PressAsync("Control+z");
        await SettleAsync();
        await CheckAsync(async () => await toast.CountAsync() == 0 && await rows.CountAsync() == 1, "Ctrl+Z in a text field leaves the data alone");
        await page.Locator("input.search").FillAsync("");
        await page.Locator("h1").ClickAsync();
        await page.EvaluateAsync("document.activeElement.blur()");
        await page.Keyboard.PressAsync("Control+z");
        await CheckAsync(async () => await rows.CountAsync() == 2 && await toast.InnerTextAsync() == "Undone: Delete Anna", "Ctrl+Z elsewhere brings the person back and says so");
        await page.Keyboard.PressAsync("Control+Shift+Z");
        await CheckAsync(async () => await rows.CountAsync() == 1, "Ctrl+Shift+Z deletes them again");
        await page.Locator(".undo-buttons .undo").ClickAsync();
        await CheckAsync(async () => await rows.CountAsync() == 2, "the button takes that back too");
        await GoAsync($"person/{ben}");
        await CheckAsync(async () => await page.Locator(".spouse").GetByText("Anna").CountAsync() == 1, "together with the marriage");

        // Undo on the page of someone who is gone then.
        var clara = await NewPersonAsync("Clara", "Female");
        await GoAsync($"person/{clara}");
        await page.Locator(".undo-buttons .undo").ClickAsync();
        await CheckAsync(async () => new Uri(page.Url).AbsolutePath == "/" && await rows.CountAsync() == 2, "undoing a new person on their page leads to the list");
        await page.Locator(".undo-buttons .redo").ClickAsync();
        await CheckAsync(async () => await rows.CountAsync() == 3, "and redo brings them back");
        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await page.Locator(".undo-buttons .undo").IsDisabledAsync(), "while a form is open undo is off");
    }

    private async Task NoSuchPageAsync()
    {
        expectedErrors.Add("404");
        var answer = await page.GotoAsync(new Uri(baseUrl, "nowhere").ToString());
        await CheckAsync(async () => answer!.Status == 404 && await page.Locator("h1").InnerTextAsync() == "Not found", "an address that does not exist says so");
        await GoAsync("Error");
        await CheckAsync(async () => await page.Locator("h1").InnerTextAsync() == "Error" && await page.Locator("header.header").IsVisibleAsync(), "the error page looks like the others");
        Check((await page.APIRequest.GetAsync(new Uri(baseUrl, "photos/999").ToString())).Status == 404, "a photo that does not exist is not found");
        foreach (var url in new[] { "person/999", "person/999/edit", "family/999", "groups/999/edit", "marriage/999/edit" })
        {
            await page.GotoAsync(new Uri(baseUrl, url).ToString());
            await CheckAsync(async () => (await page.Locator("main").InnerTextAsync()).Contains("does not exist", StringComparison.Ordinal), $"/{url} says that there is no such entry");
        }
    }
}
