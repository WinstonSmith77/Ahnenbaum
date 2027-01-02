using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Ahnenbaum.BrowserTests;

/// <summary>The family view: cards, options, map, and the styles.</summary>
public sealed partial class BrowserTest
{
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
        var card = page.Locator($".graph-card[data-edit-url='person/{anna}/edit']");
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

        await page.EvaluateAsync("document.documentElement.dataset.style = 'rainbow'; void 0");
        await CheckAsync(() => page.Locator(".spouse-line").EvaluateAsync<bool>("e => getComputedStyle(e).stroke.includes('#rainbow')"),
            "in the style 'Rainbow' the line between them has its colors too");
        await page.EvaluateAsync("document.documentElement.dataset.style = 'standard'; void 0");

        // Twice in the middle of the rings, where they overlap.
        await page.Locator(".ring").DblClickAsync();
        await page.WaitForURLAsync(new Regex($"/marriage/[0-9]+/edit\\?personId={ben}$"));
        await ReadyAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForURLAsync(new Uri(baseUrl, $"family/{ben}").ToString());
        Check(true, "a double click on the rings opens the form of the marriage, and Escape leads back to the tree");
        await SettleAsync();

        await card.ClickAsync();
        await page.WaitForURLAsync(new Uri(baseUrl, $"family/{anna}").ToString());
        await CheckAsync(async () => await page.Locator($".graph-card.root[data-edit-url='person/{anna}/edit']").CountAsync() == 1, "a click centres the family on the person");
        await SettleAsync();
        await card.DblClickAsync();
        await page.WaitForURLAsync(new Uri(baseUrl, $"person/{anna}/edit").ToString());
        Check(true, "a double click opens the edit form");
    }

    /// <summary>The tree without a selected person, with Ben and his father Carl.</summary>
    private async Task NobodySelectedAsync(int ben)
    {
        var part = page.GetByLabel("Which people are shown");
        var cards = page.Locator(".graph-card");
        var selected = page.Locator(".graph-card.root");
        var relationship = page.GetByLabel("Relationship", new() { Exact = true });

        // A choice that needs a selected person, to be kept meanwhile.
        await GoAsync($"family/{ben}");
        await part.SelectOptionAsync("Offspring only");
        await relationship.CheckAsync();
        await CheckAsync(async () => await cards.CountAsync() == 1 && await relationship.IsCheckedAsync(), "with Ben selected, only he is shown");

        await page.Locator("nav a[href='family']").ClickAsync();
        await CheckAsync(async () => await cards.CountAsync() == 2 && await selected.CountAsync() == 0 && await page.Locator("h1").InnerTextAsync() == "Family tree",
            "'Family tree' shows the largest family, not Anna, who is not connected, and selects nobody");
        await CheckAsync(async () => await part.IsDisabledAsync() && await part.InputValueAsync() == "Everyone" && await page.GetByLabel("In-laws").IsDisabledAsync()
            && await relationship.IsDisabledAsync() && !await relationship.IsCheckedAsync() && await page.Locator(".relation").CountAsync() == 0,
            "and what depends on a selected person is off");
        await CheckAsync(async () => !await part.IsVisibleAsync() && !await relationship.IsVisibleAsync() && (await page.Locator(".view-row").BoundingBoxAsync())?.Height > 0,
            "and hidden, with its space kept");

        await page.Locator($".graph-card[data-edit-url='person/{ben}/edit']").ClickAsync();
        await CheckAsync(async () => await selected.CountAsync() == 1 && await part.InputValueAsync() == "Children" && await relationship.IsCheckedAsync(), "a click selects Ben, with the choices made before");
        await part.SelectOptionAsync("Whole family");
        await relationship.UncheckAsync();
        await SettleAsync();
        await selected.ClickAsync();
        await CheckAsync(async () => await selected.CountAsync() == 0 && await cards.CountAsync() == 2 && new Uri(page.Url).AbsolutePath == "/family", "a click on the selected person selects nobody again");
    }

    private async Task StyleAsync(int ben)
    {
        async Task ChooseAsync(string style)
        {
            await page.Locator(".style-picker summary").ClickAsync();
            await page.Locator(".style-picker button", new() { HasTextString = style }).ClickAsync();
            await SettleAsync();
        }

        async Task<bool> IsAsync(string style) => await page.Locator("html").GetAttributeAsync("data-style") == style switch { "Gothic" => "gothic", "Rainbow" => "rainbow", _ => "standard" }
            && await page.Locator(".style-picker button[aria-current]").TextContentAsync() == style;

        await GoAsync($"person/{ben}/edit");
        await CheckAsync(() => IsAsync("Standard"), "the usual style comes first");
        await TypeNewPlaceAsync("Place of death", "Shelbyville");
        await ChooseAsync("Gothic");
        await CheckAsync(async () => await IsAsync("Gothic") && await NewPlace("Place of death").InputValueAsync() == "Shelbyville",
            "the style 'Gothic' applies at once and keeps what was typed");
        await CheckAsync(async () => await page.EvaluateAsync<bool>("""
            [...document.querySelectorAll('.form label, .form select, .form textarea, .form input:not([type=file])')]
                .every(e => getComputedStyle(e).fontFamily.includes('Unifraktur') && parseFloat(getComputedStyle(e).fontSize) > 16)
            """), "the form is in blackletter, larger than usual");
        await CheckAsync(async () => await page.EvaluateAsync<bool>("""
            [...document.querySelectorAll('body *')].filter(e => [...e.childNodes].some(n => n.nodeType === Node.TEXT_NODE && n.textContent.trim()) && !e.closest('script, style, .razor-helper'))
                .every(e => getComputedStyle(e).fontFamily.startsWith('UnifrakturMaguntia') || getComputedStyle(e).fontFamily.startsWith('"UnifrakturMaguntia'))
            """), "and so are all other texts");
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
        await ChooseAsync("Rainbow");
        await CheckAsync(async () => await IsAsync("Rainbow") && await page.Locator(".header").EvaluateAsync<bool>("h => getComputedStyle(h).backgroundImage.includes('gradient')"),
            "the style 'Rainbow' colors the title bar");
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(() => IsAsync("Rainbow"), "and stays when the page is loaded again");
        await ChooseAsync("Standard");
        await CheckAsync(() => IsAsync("Standard"), "'Standard' brings the usual style back");
    }

    /// <summary>The dropdown of the family view, with Ben and his father Carl.</summary>
    private async Task FamilyPartAsync(int ben)
    {
        var part = page.GetByLabel("Which people are shown");
        var side = page.GetByLabel("Which ancestors are shown");
        var cards = page.Locator(".graph-card");
        var inLaws = page.GetByLabel("In-laws");

        await GoAsync($"family/{ben}");
        await CheckAsync(async () => await part.InputValueAsync() == "Everyone" && await cards.CountAsync() == 2 && !await side.IsVisibleAsync(), "the family view starts with the whole family, without a choice of the side");
        await CheckAsync(async () => await page.EvaluateAsync<bool>("""
            () => {
                // Where the letters stand: an empty box without height at the end of the text is on their line.
                const line = e => { const mark = e.insertBefore(document.createElement('span'), e.firstChild); mark.style.display = 'inline-block'; const y = mark.getBoundingClientRect().bottom; mark.remove(); return y; };
                const [text, zoom] = ['.family-page p.muted', '[data-zoom=out]'].map(s => document.querySelector(s));
                return Math.abs(line(text) - line(zoom)) < 1 && text.getBoundingClientRect().right <= zoom.getBoundingClientRect().left;
            }
            """), "the text about the tree is on one line with the zoom buttons, left of them");
        var place = await inLaws.BoundingBoxAsync();
        await part.SelectOptionAsync("Offspring only");
        await SettleAsync();
        await CheckAsync(async () => await cards.CountAsync() == 1 && await inLaws.IsDisabledAsync() && !await side.IsVisibleAsync(), "'Offspring only' hides the father, 'In-laws' is off, and there is no side to choose");
        await part.SelectOptionAsync("Ancestors only");
        await SettleAsync();
        await CheckAsync(async () => await cards.CountAsync() == 2, "'Ancestors only' shows the father");
        await CheckAsync(async () => await side.IsVisibleAsync() && await side.InputValueAsync() == "Both", "and lets choose the side, at first both");
        var otherSpouses = page.GetByLabel("Other spouses");
        await CheckAsync(async () => await otherSpouses.IsVisibleAsync() && !await otherSpouses.IsCheckedAsync(), "and whether to show other spouses, at first not");
        await otherSpouses.CheckAsync();
        await SettleAsync();
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await otherSpouses.IsCheckedAsync() && await cards.CountAsync() == 2, "the choice of other spouses stays after loading the page again");
        await otherSpouses.UncheckAsync();
        await SettleAsync();
        await CheckAsync(async () => await inLaws.BoundingBoxAsync() is { } now && (now.X, now.Y) == (place!.X, place.Y), "which moves nothing below it");
        await side.SelectOptionAsync("Maternal only");
        await SettleAsync();
        await CheckAsync(async () => await cards.CountAsync() == 1 && await page.GetByText("No mother is recorded").IsVisibleAsync(), "'Maternal only' hides the father");
        await side.SelectOptionAsync("Paternal only");
        await SettleAsync();
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await side.InputValueAsync() == "Paternal" && await cards.CountAsync() == 2, "'Paternal only' shows him, also after loading the page again");
        await side.SelectOptionAsync("Both sides");
        await SettleAsync();
        await part.SelectOptionAsync("Ancestors and offspring");
        await SettleAsync();
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await part.InputValueAsync() == "AncestorsAndChildren" && await cards.CountAsync() == 2 && await inLaws.IsDisabledAsync() && await side.InputValueAsync() == "Both"
            && await page.GetByText("Only the ancestors and the children").IsVisibleAsync(), "'Ancestors and offspring' shows the father, at first with both sides, also after loading the page again");
        await side.SelectOptionAsync("Maternal only");
        await SettleAsync();
        await CheckAsync(async () => await cards.CountAsync() == 1 && await page.GetByText("No mother and no children are recorded").IsVisibleAsync(), "and lets choose the side too");
        await part.SelectOptionAsync("Ancestors only");
        await SettleAsync();

        await cards.Filter(new() { HasTextString = "Carl" }).ClickAsync();
        await page.Locator(".graph-card.root", new() { HasTextString = "Carl" }).WaitForAsync();
        await CheckAsync(async () => await cards.CountAsync() == 1, "'Ancestors only' hides the son of the father");
        await side.SelectOptionAsync("Paternal only");
        await SettleAsync();
        await part.SelectOptionAsync("Offspring only");
        await SettleAsync();
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await part.InputValueAsync() == "Children" && await cards.CountAsync() == 2, "'Offspring only' shows the son, also after loading the page again");
        await part.SelectOptionAsync("Whole family");
        await SettleAsync();
        await CheckAsync(async () => await inLaws.IsEnabledAsync(), "'Whole family' turns 'In-laws' on again");
        await part.SelectOptionAsync("Ancestors only");
        await SettleAsync();
        await CheckAsync(async () => await side.InputValueAsync() == "Both", "after another choice 'Ancestors only' starts with both sides again");
        await part.SelectOptionAsync("Whole family");
        await SettleAsync();

        var line = page.Locator(".child-line").First;
        var slider = page.GetByLabel("Line Sharpness", new() { Exact = true });
        await CheckAsync(async () => (await line.GetAttributeAsync("d"))!.Contains('C', StringComparison.Ordinal), "the lines of the family tree are curves");
        await page.EvaluateAsync("document.documentElement.dataset.style = 'rainbow'; void 0");
        await CheckAsync(() => line.EvaluateAsync<bool>("""
            line => getComputedStyle(line).stroke.includes('#rainbow')
                && new Set([...document.querySelectorAll('#rainbow stop')].map(s => s.getAttribute('stop-color'))).size === 7
            """), "in the style 'Rainbow' they have its seven colors");
        await page.EvaluateAsync("document.documentElement.dataset.style = 'standard'; void 0");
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

        var layout = page.GetByLabel("Layout", new() { Exact = true });
        var shown = await cards.CountAsync();
        await CheckAsync(async () => await layout.InputValueAsync() == "Ultracompact", "the tree is ultracompact at the start");
        await layout.SelectOptionAsync("Normal");
        // Kept in a cookie once the tree is laid out, which takes a while on a busy computer.
        await page.WaitForFunctionAsync("document.cookie.includes('generation-rows')");
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await layout.InputValueAsync() == "Normal" && await cards.CountAsync() == shown && await line.CountAsync() == 1,
            "'Normal' shows the same people, also when the page is loaded again");
        await menu.ClickAsync();
        await layout.SelectOptionAsync("Ultracompact");
        await SettleAsync();
        await CheckAsync(async () => await page.Locator(".graph").GetAttributeAsync("style") == size, "and with 'Ultracompact' the tree is as before");
        await layout.SelectOptionAsync("Compact");
        await page.WaitForFunctionAsync("document.cookie.split(/[=.; ]/).includes('compact')");
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await layout.InputValueAsync() == "Compact" && await cards.CountAsync() == shown && await line.CountAsync() == 1,
            "'Compact' shows the same people, also when the page is loaded again");
        await menu.ClickAsync();
        await layout.SelectOptionAsync("Ultracompact");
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

    /// <summary>The page with the map, with Ben and his mother Anna. The places come from <see cref="FakeMapService"/>.</summary>
    private async Task MapAsync(int anna, int ben)
    {
        var markers = page.Locator(".map-place");
        var map = page.Locator(".header nav a[href=map]");
        var tree = page.Locator(".view-switch");

        await GoAsync($"person/{anna}/edit");
        await TypeNewPlaceAsync("Place of birth", "Springfield");
        await SaveAsync(anna);
        await GoAsync($"person/{ben}/edit");
        await TypeNewPlaceAsync("Place of birth", "Ogdenville");
        await page.GetByLabel("Mother").SelectOptionAsync(Id(anna));
        await SettleAsync();
        await SaveAsync(ben);

        await GoAsync($"family/{ben}");
        await map.ClickAsync();
        await CheckAsync(async () => await markers.CountAsync() == 2 && await page.Locator(".family-map path.leaflet-interactive").CountAsync() == 0 && await page.Locator(".graph-card").CountAsync() == 0,
            "the map opened in the title bar shows both places of birth, without a line between them");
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
        await CheckAsync(async () => await page.Locator(".map-kinds input").EvaluateAllAsync<bool>("l => l.length === 3 && new Set(l.map(e => e.getBoundingClientRect().left)).size === 1"),
            "the checkboxes for the places are right below each other");

        await page.Locator(".map-place[title=Springfield]").ClickAsync();
        await page.Locator(".map-popup a", new() { HasTextString = "Anna" }).ClickAsync();
        await CheckAsync(() => Task.FromResult(PersonPage(anna).IsMatch(page.Url)), "a click on a person in the list of a place opens their page");

        // The map does not depend on the person selected in the tree, nor on whom the tree shows.
        await GoAsync($"family/{anna}");
        await page.GetByLabel("Which people are shown").SelectOptionAsync("Ancestors");
        await CheckAsync(async () => await page.Locator(".graph-card").CountAsync() == 1, "the tree shows only the ancestors of the mother");
        await map.ClickAsync();
        await CheckAsync(async () => await markers.CountAsync() == 2, "the map still shows everyone");
        await CheckAsync(async () => await page.Locator("h1").InnerTextAsync() == "Map" && await page.Locator("main a[href^='person/'], .view-options select").CountAsync() == 0,
            "the map names no selected person and has no filter that depends on one");
        await page.EvaluateAsync("""
            const remove = L.Map.prototype.remove;
            window.__removed = 0;
            L.Map.prototype.remove = function () { window.__removed++; return remove.call(this); }; void 0
            """);
        await tree.ClickAsync();
        await CheckAsync(async () => await page.EvaluateAsync<int>("window.__removed") == 1 && page.Url.EndsWith($"/family/{anna}", StringComparison.Ordinal), "the map ends when the button 'Tree' brings the tree back, with the same person selected");
        await page.GetByLabel("Which people are shown").SelectOptionAsync("Everyone");
        await OptionsSavedAsync("");
        await map.ClickAsync();
        await CheckAsync(async () => await markers.CountAsync() == 2, "the map can be opened again");
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => await markers.CountAsync() == 2, "the map stays when the page is loaded again");
        await CheckAsync(async () => await tree.GetAttributeAsync("href") == $"family/{anna}", "and its button 'Tree' still leads to the person selected before");

        await GoAsync($"person/{anna}/edit");
        await Place("Place of death").SelectOptionAsync(new SelectOptionValue { Label = "Ogdenville" });
        await SettleAsync();
        await SaveAsync(anna);
        await GoAsync("map");
        var (births, deaths) = (page.GetByLabel("Births", new() { Exact = true }), page.GetByLabel("Deaths", new() { Exact = true }));
        var ogdenville = page.Locator(".map-place[title=Ogdenville]");
        await CheckAsync(async () => await ogdenville.TextContentAsync() == "2", "the map counts births and deaths");
        await births.UncheckAsync();
        await CheckAsync(async () => await markers.CountAsync() == 1 && await ogdenville.TextContentAsync() == "1", "without 'Births' only the place of death is left");
        await OptionsSavedAsync("births-hidden");
        await page.ReloadAsync();
        await ReadyAsync();
        await CheckAsync(async () => !await births.IsCheckedAsync() && await markers.CountAsync() == 1, "the choice stays when the page is loaded again");
        await deaths.UncheckAsync();
        await CheckAsync(async () => await markers.CountAsync() == 0 && await page.GetByText("None of the chosen places are recorded for these people.").IsVisibleAsync(), "without 'Deaths' too the map is empty and says so");
        await births.CheckAsync();
        await CheckAsync(async () => await markers.CountAsync() == 2, "'Births' brings them back");
        await OptionsSavedAsync("deaths-hidden");

        await GoAsync($"person/{ben}/edit");
        await TypeNewPlaceAsync("Place of birth", "Nowhere");
        await SaveAsync(ben);
        await GoAsync("map");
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

        await page.Locator(".header nav a[href=family]").ClickAsync();
        await CheckAsync(async () => await page.Locator(".graph-card").CountAsync() == 2 && await page.Locator(".family-map").CountAsync() == 0, "'Family tree' in the title bar leaves the map for the tree");
    }

    /// <summary>Waits until the choices of the family view are in their cookie, so that they are still there after the page is loaded again.</summary>
    private async Task OptionsSavedAsync(string options) =>
        await page.WaitForFunctionAsync("options => document.cookie.split('; ').includes('ahnenbaum.family=' + options)", options);
}
