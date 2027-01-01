using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Ahnenbaum.BrowserTests;

/// <summary>What Save does when something is in the way: other tabs, unfinished input, files that cannot be read.</summary>
public sealed partial class BrowserTest
{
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

    /// <summary>A photo that cannot be written, as on a full disk, leaves the form open with everything typed, and it can be saved later.</summary>
    private async Task FailedSaveAsync(int anna, int ben)
    {
        expectedErrors.Add("The form could not be saved.");
        var error = page.Locator("p.error").First;
        async Task RefusesAsync(string form, Func<Task<bool>> kept)
        {
            // A file where the folder for the photos belongs.
            var folder = Path.Combine(directory, "images");
            var existed = Directory.Exists(folder);
            if (existed)
            {
                Directory.Move(folder, folder + ".away");
            }

            await File.WriteAllTextAsync(folder, "");
            await page.Locator("button[type=submit]").First.ClickAsync();
            await CheckAsync(async () => await error.CountAsync() == 1 && (await error.InnerTextAsync()).StartsWith("The data could not be saved.", StringComparison.Ordinal) && await kept(),
                $"{form} says when the data could not be saved, and keeps what was typed");
            File.Delete(folder);
            if (existed)
            {
                Directory.Move(folder + ".away", folder);
            }
        }

        await GoAsync($"person/{ben}/edit");
        await page.GetByLabel("Last name", new() { Exact = true }).SelectOptionAsync("new");
        await page.GetByPlaceholder("Type the new last name").First.FillAsync("Miller");
        await Field("Date of birth").FillAsync("1850");
        await MediaTabAsync();
        await page.Locator("#panel-media input[type=file]").SetInputFilesAsync(Photo("dated.jpg"));
        await page.Locator("#panel-media .photo-item").WaitForAsync();
        await RefusesAsync("the person form", async () => await Field("Date of birth").InputValueAsync() == "1850"
            && await page.GetByPlaceholder("Type the new last name").First.InputValueAsync() == "Miller" && await page.Locator("#panel-media .photo-item").CountAsync() == 1);
        await SaveAsync(ben);
        await CheckAsync(async () => (await page.Locator("h1").InnerTextAsync()).EndsWith("Ben Miller", StringComparison.Ordinal) && await page.Locator("img.portrait").CountAsync() == 1, "the second try saves the person");

        await GoAsync($"marriage/new?personId={anna}");
        await page.GetByLabel("married to").SelectOptionAsync(Id(ben));
        await page.GetByLabel("Date of marriage").FillAsync("1875");
        await page.Locator("input[type=file]").SetInputFilesAsync(Photo("dated.jpg"));
        await page.Locator(".photo-item").WaitForAsync();
        await RefusesAsync("the marriage form", async () => await page.GetByLabel("Date of marriage").InputValueAsync() == "1875" && await page.Locator(".photo-item").CountAsync() == 1);
        await page.Locator("button[type=submit]").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/marriage/", StringComparison.Ordinal));
        await GoAsync($"person/{anna}");
        await CheckAsync(async () => await page.Locator(".spouse").CountAsync() == 1 && (await page.Locator(".spouse").InnerTextAsync()).Contains("married 1875", StringComparison.Ordinal),
            "the second try saves the marriage once");
    }

    /// <summary>Save refuses while photos are read or a new person is typed in but not added, and never overwrites what was changed in another tab.</summary>
    private async Task NothingLostAsync(int anna, int ben)
    {
        var save = page.Locator("button[type=submit]").First;
        var error = page.Locator("p.error").First;

        // The browser holds the photo back until Save was clicked: even a large one can be faster than the click.
        var large = Path.Combine(directory, "slow.jpg");
        await File.WriteAllBytesAsync(large, [.. await File.ReadAllBytesAsync(Photo("dated.jpg")), .. new byte[18 * 1024 * 1024]]);
        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        await page.EvaluateAsync("""
            const read = Blob.prototype.arrayBuffer, released = new Promise(resolve => window.__release = resolve);
            Blob.prototype.arrayBuffer = async function () { await released; return read.call(this); }; void 0
            """);
        await page.Locator("#panel-media input[type=file]").SetInputFilesAsync(large);
        await save.ClickAsync();
        await error.WaitForAsync();
        await CheckAsync(async () => (await error.InnerTextAsync()).StartsWith("Please wait until the photos are loaded", StringComparison.Ordinal) && IsEditPage(), "Save waits for a photo that is still loading");
        // A second choice would make the browser forget the files of the first one that are not read yet.
        Check(await page.Locator("#panel-media input[type=file]").IsDisabledAsync(), "until then no other photos can be chosen");
        await page.EvaluateAsync("window.__release()");
        // 18 MB go to the server now, while the other groups of checks keep the computer busy: that can take more than the usual 10 s.
        await page.Locator("#panel-media .photo-item").WaitForAsync(new() { Timeout = 60_000 });
        await CheckAsync(async () => await page.Locator("#panel-media input[type=file]").IsEnabledAsync(), "afterwards they can");
        await SaveAsync(ben);
        await CheckAsync(async () => await page.Locator("img.portrait").CountAsync() == 1, "and stores it afterwards");

        // A date entered for the photo goes before that of its file; one that is no date is refused.
        await GoAsync($"person/{ben}/edit");
        await MediaTabAsync();
        var taken = page.GetByLabel("Date of photo 1");
        await taken.FillAsync("sometime");
        await taken.BlurAsync();
        await SettleAsync();
        await save.ClickAsync();
        await error.WaitForAsync();
        Check(IsEditPage() && (await error.InnerTextAsync()).StartsWith("Please check the date of the photo", StringComparison.Ordinal), "Save refuses a photo date that is none");
        await taken.FillAsync("July 1987");
        await taken.BlurAsync();
        await SettleAsync();
        await SaveAsync(ben);
        await CheckAsync(async () => (await page.Locator("img.portrait").GetAttributeAsync("data-hover"))?.Contains("July 1987", StringComparison.Ordinal) == true, "the entered date of the photo is shown");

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

        // The refused form shows another spouse than the stored marriage, which is the one that is removed.
        var otto = await tab.GetByLabel("married to").Locator("option", new() { HasTextString = "Otto" }).GetAttributeAsync("value");
        await tab.GetByLabel("married to").SelectOptionAsync(otto!);
        await tab.Locator("button[type=submit]").First.ClickAsync();
        await other.SettleAsync();
        await tab.GetByRole(AriaRole.Button, new() { Name = "Remove marriage" }).ClickAsync();
        await tab.GetByRole(AriaRole.Button, new() { Name = "Yes, remove" }).ClickAsync();
        await tab.WaitForURLAsync(new Regex("/person/[0-9]+$"));
        await other.ReadyAsync();
        await tab.EvaluateAsync("document.activeElement.blur()");
        await tab.Keyboard.PressAsync("Control+z");
        await tab.Locator(".toast").WaitForAsync();
        var undone = await tab.Locator(".toast").InnerTextAsync();
        Check(undone.StartsWith("Undone: Remove the marriage of", StringComparison.Ordinal) && undone.Contains("Ben", StringComparison.Ordinal) && !undone.Contains("Otto", StringComparison.Ordinal),
            "removing a marriage after a refused save names the stored couple");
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

        // Save pressed twice at once, while the photo is being stored: once more would be a second step for undo.
        await GoAsync("person/new");
        await Field("First name 1").FillAsync("Twice");
        await MediaTabAsync();
        await page.Locator("#panel-media input[type=file]").SetInputFilesAsync(large);
        await page.Locator("#panel-media .photo-item").WaitForAsync();
        await page.EvaluateAsync("(() => { const save = document.querySelector('button[type=submit]'); save.click(); save.click(); })()");
        await page.WaitForURLAsync(AnyPersonPage());
        await SettleAsync();
        await GoAsync("");
        var twice = page.Locator("table tbody tr td:first-child", new() { HasTextString = "Twice" });
        await CheckAsync(async () => await twice.CountAsync() == 1, "a double click on Save adds a person once");
        await page.Locator(".undo-buttons .undo").ClickAsync();
        await CheckAsync(async () => await twice.CountAsync() == 0, "and one undo takes them back");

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
        expectedErrors.AddRange(["The chosen JSON export could not be read.", "The chosen backup could not be read."]);
        const string Unreadable = "window.__read = Blob.prototype.arrayBuffer; Blob.prototype.arrayBuffer = () => Promise.reject(new DOMException('gone', 'NotReadableError')); void 0";
        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await Field("Date of birth").GetAttributeAsync("maxlength") == "100" && await Field("Date of death").GetAttributeAsync("maxlength") == "100",
            "no date can be longer than an import accepts");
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
        // Wait for the save: leaving at once could be faster.
        await page.WaitForFunctionAsync("!location.pathname.endsWith('/edit')");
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
        await CheckAsync(other.AsksBeforeClosingAsync, "the browser asks before the tab is closed with only a member chosen");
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
}
