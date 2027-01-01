using Microsoft.Playwright;

namespace Ahnenbaum.BrowserTests;

/// <summary>Export, import, backup and restore.</summary>
public sealed partial class BrowserTest
{
    /// <summary>Replaces the dialog of the browser: cancelled while <c>window.__cancel</c> is set, else it keeps the file in memory.</summary>
    private const string SaveDialog = """
        window.__cancel = false;
        window.__saved = null;
        window.__removed = 0;
        window.showSaveFilePicker = async options => {
            if (window.__cancel)
                throw new DOMException('Cancelled', 'AbortError');
            const chunks = [];
            return {
                name: options.suggestedName,
                // The real dialog creates an empty file at once.
                getFile: async () => new Blob(window.__existing ? ['older'] : []),
                remove: async () => { window.__removed++; },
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

    private async Task ExportFilesAsync()
    {
        var oneDrive = Path.Combine(directory, "onedrive");
        var message = page.Locator(".header-message");
        await GoAsync("");

        await page.EvaluateAsync("window.__cancel = true");
        await ExportAsync("Export JSON", "Folder …");
        await SettleAsync();
        await CheckAsync(async () => await message.CountAsync() == 0, "a cancelled save dialog leaves no message");
        await page.EvaluateAsync("window.__cancel = false");

        foreach (var (export, extension) in new[] { ("Export GEDCOM", ".ged"), ("Export JSON", ".json"), ("Database backup", ".zip") })
        {
            await GoAsync("");
            await ExportAsync(export, "Folder …");
            await message.WaitForAsync();
            var name = await page.EvaluateAsync<string>("window.__saved.name");
            var data = Convert.FromBase64String(await page.EvaluateAsync<string>("window.__saved.data"));
            await CheckAsync(async () => name.EndsWith(extension, StringComparison.Ordinal) && data.Length > 0 && (await message.InnerTextAsync()).Contains(name, StringComparison.Ordinal),
                $"'{export}' saves {name} in the chosen folder ({data.Length} bytes)");

            await GoAsync("");
            await ExportAsync(export, "OneDrive");
            await message.WaitForAsync();
            var path = Path.Combine(oneDrive, "ahnenbaum" + extension);
            await CheckAsync(async () => File.Exists(path) && (await message.InnerTextAsync()).Contains(path, StringComparison.Ordinal), $"'{export}' saves {Path.GetFileName(path)} in OneDrive");
        }

        // While the file is made, a progress bar says so.
        await GoAsync("");
        var release = new TaskCompletionSource();
        await page.RouteAsync("**/export/json", async route =>
        {
            await release.Task;
            await route.ContinueAsync();
        });
        await ExportAsync("Export JSON", "Folder …");
        var busy = page.Locator(".header-busy progress");
        await busy.WaitForAsync();
        Check(await message.CountAsync() == 0, "a progress bar shows that a file is being saved");
        release.SetResult();
        await message.WaitForAsync();
        await CheckAsync(async () => await busy.CountAsync() == 0, "and goes away when it is saved");
        await page.UnrouteAsync("**/export/json");

        await GoAsync("");
        expectedErrors.Add("/export/json");
        await page.RouteAsync("**/export/json", route => route.FulfillAsync(new() { Status = 500 }));
        await ExportAsync("Export JSON", "Folder …");
        await message.WaitForAsync();
        await CheckAsync(async () => (await message.InnerTextAsync()).Contains("could not be saved", StringComparison.Ordinal), "says when a file could not be saved");
        await CheckAsync(async () => await page.EvaluateAsync<int>("window.__removed") == 1, "and leaves no empty file behind");
        await page.EvaluateAsync("window.__existing = true");
        await ExportAsync("Export JSON", "Folder …");
        await SettleAsync();
        await CheckAsync(async () => await page.EvaluateAsync<int>("window.__removed") == 1, "but keeps an existing file that was to be replaced");
        await page.UnrouteAsync("**/export/json");

        await GoAsync("");
        await page.EvaluateAsync("delete window.showSaveFilePicker");
        var download = await page.RunAndWaitForDownloadAsync(() => ExportAsync("Export JSON", "Folder …"));
        Check(download.SuggestedFilename.EndsWith(".json", StringComparison.Ordinal), "without such a dialog the file is downloaded");
    }

    /// <summary>Brings back the files that the app exports, from a folder and from OneDrive, and refuses others.</summary>
    private async Task ImportFilesAsync()
    {
        var files = new Dictionary<string, string>();
        using (var http = new HttpClient())
        {
            foreach (var (export, extension) in new[] { ("json", ".json"), ("database", ".zip") })
            {
                files[extension] = Path.Combine(directory, "exported" + extension);
                await File.WriteAllBytesAsync(files[extension], await http.GetByteArrayAsync(new Uri(baseUrl, $"export/{export}")));
                File.Copy(files[extension], Path.Combine(directory, "onedrive", "ahnenbaum" + extension));
            }
        }

        await GoAsync("");
        var people = await page.Locator("table tbody tr").CountAsync();

        // Each time a person more than in the file, who is gone again afterwards.
        foreach (var (url, file, action) in new[] { ("import", files[".json"], "Replace all data"), ("restore", files[".zip"], "Restore") })
        {
            foreach (var fromFolder in new[] { true, false })
            {
                var extra = await NewPersonAsync("Extra", "Male");
                await GoAsync($"family/{Id(extra)}");
                await page.EvaluateAsync($"Blazor.navigateTo('{url}')");
                await page.WaitForURLAsync(new Uri(baseUrl, url).ToString());
                await SettleAsync();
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
                await page.Locator(".header nav a[href=map]").ClickAsync();
                await CheckAsync(async () => await page.Locator(".view-switch").GetAttributeAsync("href") == "family", $"after /{url} the map does not lead back to the tree of someone from before");
                await page.ReloadAsync();
                await ReadyAsync();
                await CheckAsync(async () => await page.Locator(".view-switch").GetAttributeAsync("href") == "family", $"after /{url} also not when the map is loaded again");
                await GoAsync("");
                await CheckAsync(async () => await page.Locator("table tbody tr").CountAsync() == people, $"/{url} brings back the file from {(fromFolder ? "a folder" : "OneDrive")}");
            }
        }

        // A file where the folder for the photos belongs: they cannot be written, as on a full disk.
        expectedErrors.Add("The data could not be imported.");
        var blocked = Path.Combine(directory, "images");
        if (Directory.Exists(blocked))
        {
            Directory.Move(blocked, blocked + ".away");
        }

        await File.WriteAllTextAsync(blocked, "");
        var withPhoto = Path.Combine(directory, "with-photo.json");
        var photo = Convert.ToBase64String(await File.ReadAllBytesAsync(Photo("dated.jpg")));
        await File.WriteAllTextAsync(withPhoto,
            $$"""{"format":"ahnenbaum","version":8,"exportedAt":"2026-01-01T00:00:00Z","people":[{"firstNames":["Kim"],"photos":[{"updatedAt":"2026-01-01T00:00:00Z","data":"{{photo}}"}]}]}""");
        await GoAsync("import");
        await page.Locator("input[type=file]").SetInputFilesAsync(withPhoto);
        var replace = page.GetByRole(AriaRole.Button, new() { Name = "Replace all data" });
        await replace.ClickAsync();
        await CheckAsync(async () => await page.Locator("p.error").GetByText("The data could not be replaced, so nothing was changed.").CountAsync() == 1 && await replace.IsEnabledAsync(),
            "/import says when the data could not be replaced, and it can be tried again");
        File.Delete(blocked);
        await replace.ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Show people" }).WaitForAsync();
        await GoAsync("");
        await CheckAsync(async () => await page.Locator("table tbody tr").CountAsync() == 1 && await page.Locator("table tbody").GetByText("Kim").CountAsync() == 1,
            "the second try imports the file");

        expectedErrors.Add("The backup cannot be used.");
        await GoAsync("restore");
        await page.Locator("input[type=file]").SetInputFilesAsync(files[".json"]);
        await page.Locator("p.error").WaitForAsync();
        await CheckAsync(async () => await page.Locator(".import-summary").CountAsync() == 0, "/restore refuses a file that is no backup");
    }

    /// <summary>Two apps of their own, whose database folder does not exist yet.</summary>
    private async Task FirstStartAsync()
    {
        await GoAsync("");
        var question = page.Locator(".first-start");
        await CheckAsync(async () => await page.Locator("table tbody tr").CountAsync() == 2 && await question.CountAsync() == 0, "with people the start page does not ask for a backup");
        var backup = Path.Combine(directory, "first-start.zip");
        using (var http = new HttpClient())
        {
            await File.WriteAllBytesAsync(backup, await http.GetByteArrayAsync(new Uri(baseUrl, "export/database")));
        }

        var database = Path.Combine("new", "test.abdb");
        await using var forNew = await TestApp.StartAsync(database);
        await using var forBackup = await TestApp.StartAsync(database);

        var empty = new BrowserTest(page, forNew.Url, forNew.Directory);
        await empty.GoAsync("");
        await CheckAsync(async () => (await question.InnerTextAsync()).Contains(Path.Combine(forNew.Directory, "new"), StringComparison.Ordinal), "without a database folder the start page asks and names the folder");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create a new database" }).ClickAsync();
        await CheckAsync(async () => await question.CountAsync() == 0 && await page.GetByText("Add the first person").IsVisibleAsync(), "'Create a new database' goes on with the first person");
        await empty.GoAsync("");
        await CheckAsync(async () => await page.GetByText("Add the first person").IsVisibleAsync() && await question.CountAsync() == 0, "and it is not asked again");

        await new BrowserTest(page, forBackup.Url, forBackup.Directory).GoAsync("");
        await page.GetByRole(AriaRole.Link, new() { Name = "Restore a backup" }).ClickAsync();
        await page.WaitForURLAsync(new Uri(forBackup.Url, "restore").ToString());
        await SettleAsync();
        await page.Locator("input[type=file]").SetInputFilesAsync(backup);
        await page.Locator(".import-summary").WaitForAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Restore", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Show people" }).ClickAsync();
        await CheckAsync(async () => await page.Locator("table tbody tr").CountAsync() == 2 && await question.CountAsync() == 0, "'Restore a backup' brings back its people");
        Check(forNew.Errors().Count == 0 && forBackup.Errors().Count == 0, "neither app logged an error");

        // Away from the app before it is stopped, as the page would report the lost connection.
        await GoAsync("");
    }

    private async Task ExportAsync(string export, string target)
    {
        await page.Locator("details.menu summary").First.ClickAsync();
        await SettleAsync();
        await page.GetByRole(AriaRole.Group, new() { Name = export }).GetByText(target).ClickAsync();
    }
}
