using System.Text.Json;
using Microsoft.Playwright;

namespace Ahnenbaum.BrowserTests;

/// <summary>
/// Takes the pictures of the READMEs (docs/pictures) in every language, from an app of their own with the made-up family of Pictures/family.json.
/// The version number is hidden, so that a picture only changes when the look of the app does; the others keep their file.
/// </summary>
public static class ReadmePictures
{
    private const string Root = "Karl Johann Lindner";

    // The note is the only text of the family in a language.
    private static readonly (string Language, string Locale, string Note)[] Languages =
    [
        ("en", "en-US", "Took over the clockmaker's shop of his father."),
        ("de", "de-DE", "Übernahm die Uhrmacherwerkstatt seines Vaters."),
        ("da", "da-DK", "Overtog sin fars urmagerværksted."),
    ];

    /// <summary>Returns 0; a failure is thrown.</summary>
    public static async Task<int> TakeAsync()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "chrome", Headless = true });
        var results = await Task.WhenAll(Languages.Select(l => TakeAsync(browser, l.Language, l.Locale, l.Note)));
        foreach (var result in results.SelectMany(r => r))
        {
            Console.WriteLine(result);
        }

        return 0;
    }

    private static async Task<string[]> TakeAsync(IBrowser browser, string language, string locale, string note)
    {
        await using var app = await TestApp.StartAsync();
        var id = await ImportAsync(browser, app, note);
        return
        [
            await ShootAsync("tree", "standard", $"family/{id}", 900),
            await ShootAsync("person", "standard", $"person/{id}", 900),
            await ShootAsync("gothic", "gothic", $"family/{id}", 940),
            await ShootAsync("map", "standard", $"family/{id}", 900, "map", OpenPlaceAsync),
        ];

        async Task<string> ShootAsync(string name, string style, string path, int height, string view = "relations", Func<IPage, Task>? prepare = null)
        {
            await using var context = await browser.NewContextAsync(new()
            {
                Locale = locale, DeviceScaleFactor = 1.5f, ViewportSize = new() { Width = 1280, Height = height },
            });
            await context.AddCookiesAsync(
            [
                new() { Name = "ahnenbaum.style", Value = style, Url = app.Url.ToString() },
                new() { Name = "ahnenbaum.family", Value = view, Url = app.Url.ToString() },
            ]);
            var page = await context.NewPageAsync();
            await OpenAsync(page, new Uri(app.Url, path));
            await page.AddStyleTagAsync(new() { Content = ".version { visibility: hidden; }" });
            if (prepare is not null)
            {
                await prepare(page);
            }

            // The tree is fitted into the window and its lines fade in.
            await page.WaitForTimeoutAsync(1500);
            var picture = await page.ScreenshotAsync();

            var file = Path.Combine(TestApp.RepositoryRoot(), "docs", "pictures", $"{name}-{language}.png");
            if (File.Exists(file) && await LooksSameAsync(page, await File.ReadAllBytesAsync(file), picture))
            {
                return $"unchanged  {name}-{language}.png";
            }

            await File.WriteAllBytesAsync(file, picture);
            return $"CHANGED    {name}-{language}.png";
        }
    }

    /// <summary>Waits until all three places are found, one per second, and opens the list of one.</summary>
    private static async Task OpenPlaceAsync(IPage page)
    {
        await page.Locator(".map-place").Nth(2).WaitForAsync();
        await page.WaitForTimeoutAsync(500);
        await page.Locator(".map-place[title=Rosenau]").ClickAsync();
        await page.Locator(".map-popup").WaitForAsync();
        await page.WaitForTimeoutAsync(1000);

        var tiles = await page.EvaluateAsync<string[]>("() => [...document.querySelectorAll('.leaflet-tile')].map(t => new URL(t.src).pathname)");
        var missing = tiles.Where(t => !File.Exists(FakeMapService.TileFile(t))).Order(StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException($"Get these parts of the map from https://tile.openstreetmap.org and keep them as Pictures/map/zoom-x-y.png: {string.Join(' ', missing)}");
        }
    }

    /// <summary>
    /// Whether nobody could tell the pictures apart. Chrome smooths edges a little differently each time (less than 1 % of the pixels, by up to 53 of 255),
    /// so the bytes cannot be compared.
    /// </summary>
    private static Task<bool> LooksSameAsync(IPage page, byte[] before, byte[] after) => page.EvaluateAsync<bool>("""
        async pictures => {
            const [a, b] = await Promise.all(pictures.map(async picture => {
                const image = new Image();
                image.src = 'data:image/png;base64,' + picture;
                await image.decode();
                const context = new OffscreenCanvas(image.width, image.height).getContext('2d');
                context.drawImage(image, 0, 0);
                return context.getImageData(0, 0, image.width, image.height);
            }));
            if (a.width !== b.width || a.height !== b.height) {
                return false;
            }
            let changed = 0;
            for (let i = 0; i < a.data.length; i += 4) {
                const difference = Math.max(...[0, 1, 2].map(k => Math.abs(a.data[i + k] - b.data[i + k])));
                if (difference > 80) {
                    return false;
                }
                changed += difference > 0 ? 1 : 0;
            }
            return changed < a.data.length / 4 * 0.02;
        }
        """, new[] { Convert.ToBase64String(before), Convert.ToBase64String(after) });

    /// <summary>Imports the family and returns the id of the person in the middle.</summary>
    private static async Task<string> ImportAsync(IBrowser browser, TestApp app, string note)
    {
        var family = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Pictures", "family.json"));
        var file = Path.Combine(app.Directory, "family.json");
        await File.WriteAllTextAsync(file, family.Replace("\"KARLS-NOTE\"", JsonSerializer.Serialize(note), StringComparison.Ordinal));

        await using var context = await browser.NewContextAsync(new() { Locale = "en-US" });
        var page = await context.NewPageAsync();
        await OpenAsync(page, new Uri(app.Url, "import"));
        await page.Locator("input[type=file]").SetInputFilesAsync(file);
        await page.Locator(".import-summary button").ClickAsync();
        await page.GetByText("Show people").WaitForAsync();
        await OpenAsync(page, app.Url);
        var link = await page.Locator("table a", new() { HasTextString = Root }).GetAttributeAsync("href");
        return link!.Split('/')[^1];
    }

    private static async Task OpenAsync(IPage page, Uri url)
    {
        await page.GotoAsync(url.ToString(), new() { WaitUntil = WaitUntilState.NetworkIdle });
        await page.WaitForTimeoutAsync(500);
    }
}
