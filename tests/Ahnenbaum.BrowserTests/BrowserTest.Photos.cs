using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Ahnenbaum.BrowserTests;

/// <summary>The photos of people and marriages.</summary>
public sealed partial class BrowserTest
{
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
            "l => l.length === 2 && l.every(i => i.complete && i.naturalWidth > 0 && i.getBoundingClientRect().width >= 400 && i.getBoundingClientRect().bottom <= innerHeight && i.getBoundingClientRect().right <= innerWidth)"),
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
        await CheckAsync(async () => await page.Locator(".photo-item .photo-date").EvaluateAllAsync<bool>("l => l.length === 2 && l.every(e => e.offsetWidth === 160 && e.scrollWidth <= e.clientWidth)"),
            "the field for the date of a photo is hardly wider than the picture");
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
        await CheckAsync(async () => await page.Locator($".graph-card[data-edit-url='person/{ben}/edit'] img.thumb").GetAttributeAsync("src") == main + "&small=true",
            "the family view shows the main photo");
        await CheckAsync(async () => await page.Locator($".graph-card[data-edit-url='person/{ben}/edit']").EvaluateAsync<bool>("""
            card => {
                const photo = card.querySelector('.thumb'), name = card.querySelector('.name');
                return photo.offsetWidth === 64 && photo.offsetHeight === 80 && photo.offsetParent === card && photo.offsetLeft < 10 && card.scrollHeight <= card.clientHeight && name.scrollWidth <= name.clientWidth;
            }
            """), "large enough, and it fits into the card beside the name");
        await page.Locator($".graph-card[data-edit-url='person/{ben}/edit'] .thumb-box").HoverAsync();
        await SettleAsync();
        var all = page.Locator(".hover-photos img");
        await CheckAsync(async () => await all.CountAsync() == 2 && await all.Nth(0).GetAttributeAsync("src") == main + "&small=true" && await all.Nth(1).GetAttributeAsync("src") == first + "&small=true"
            && (await all.Nth(0).BoundingBoxAsync())!.X < (await all.Nth(1).BoundingBoxAsync())!.X, "hovering over it shows all photos of the person, the main one at the left");
        await CheckAsync(async () => (await page.Locator(".hover-photos p").InnerTextAsync()).EndsWith("\n* Ogdenville", StringComparison.Ordinal),
            "with the place of birth on a line of its own below the name");
        await CheckAsync(async () => await all.EvaluateAllAsync<bool>("l => l.every(i => i.complete && i.naturalWidth > 0 && i.getBoundingClientRect().width >= 215"
            + " && i.getBoundingClientRect().bottom <= innerHeight && i.getBoundingClientRect().right <= innerWidth)"), "all of them are large and fit into the window");
        await page.Mouse.MoveAsync(0, 0);
        await SettleAsync();
        await CheckAsync(async () => await page.Locator(".hover-text").CountAsync() == 0 && await all.CountAsync() == 0, "and hides it again");

        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Remove photo" }).First.ClickAsync();
        await SettleAsync();
        await SaveAsync(ben);
        await GoAsync($"family/{ben}");
        await page.Locator($".graph-card[data-edit-url='person/{ben}/edit'] .thumb-box").HoverAsync();
        await SettleAsync();
        await CheckAsync(async () => await all.EvaluateAllAsync<bool>("l => l.length === 1 && l[0].naturalWidth > 0 && l[0].getBoundingClientRect().width >= 215"
            + " && l[0].getBoundingClientRect().bottom <= innerHeight && l[0].getBoundingClientRect().right <= innerWidth"), "a single photo is shown as large");

        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Remove photo" }).First.ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await listed.CountAsync() == 0, "'Remove photo' takes each photo out of the list");
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator("img.portrait").CountAsync() == 0
            && (await page.APIRequest.GetAsync(new Uri(baseUrl, main!).ToString())).Status == 404, "removes the photos on Save");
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
        await page.EvaluateAsync("document.documentElement.dataset.style = 'gothic'; void 0");
        await CheckAsync(async () => await box.EvaluateAsync<bool>("b => getComputedStyle(b).backgroundColor === 'rgb(236, 216, 178)'"), "in the color of the chosen style");
        await page.EvaluateAsync("document.documentElement.dataset.style = 'standard'; void 0");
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
}
