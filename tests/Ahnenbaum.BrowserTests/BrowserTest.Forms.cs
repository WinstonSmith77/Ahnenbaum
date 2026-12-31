using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Ahnenbaum.BrowserTests;

/// <summary>The forms: relatives, names, levels of certainty, tabs, Escape, and the assistant for missing places.</summary>
public sealed partial class BrowserTest
{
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
        await CheckAsync(AsksBeforeClosingAsync, "the browser asks before the tab is closed with only a spouse chosen");

        await page.Locator("button.remove[aria-label^='Remove Anna']").ClickAsync();
        await SettleAsync();
        await CheckAsync(async () => await add.CountAsync() == 1, "shows the dropdown again after removing the spouse");
        await CheckAsync(async () => !await AsksBeforeClosingAsync(), "and closing the tab asks no longer, as nothing is changed then");

        await add.SelectOptionAsync(Id(anna));
        await SettleAsync();
        await SaveAsync(ben);
        await GoAsync($"person/{ben}/edit");
        await CheckAsync(async () => await page.Locator("ul.picked li", new() { HasTextString = "Anna" }).CountAsync() == 1 && await add.CountAsync() == 0,
            "keeps the saved spouse, still without a dropdown");
    }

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
        await CheckAsync(async () => await page.Locator($".graph-card[data-edit-url='person/{ben}/edit'] .dates.doubts").CountAsync() == 1, "so does the card with the date");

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
        // The address changes before the form is there, and the page before it looks ready too.
        await page.Locator("[data-cancel]").WaitForAsync();
        await ReadyAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForURLAsync(PersonPage(ben));
        Check(true, "Escape cancels the marriage form");

        await GoAsync("groups/new");
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForURLAsync(new Regex("/groups$"));
        Check(true, "Escape cancels the group form");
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

    /// <summary>An inline form for a new relative follows changes of the person around it, without taking them for input or losing its own.</summary>
    private async Task UntouchedInlineFormAsync()
    {
        var inline = page.Locator(".new-person");
        await GoAsync("person/new");
        await Field("First name 1").FillAsync("Dora");
        foreach (var (label, name) in new[] { ("Last name", "Miller"), ("Birth name", "Baker") })
        {
            await page.GetByLabel(label, new() { Exact = true }).SelectOptionAsync("new");
            await page.GetByLabel($"New: {label}", new() { Exact = true }).FillAsync(name);
        }

        await page.Locator(".boxes select").First.SelectOptionAsync("new");
        await inline.WaitForAsync();
        await Field("Sex").First.SelectOptionAsync("Female");
        await SettleAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await CheckAsync(() => Task.FromResult(AnyPersonPage().IsMatch(page.Url)), "an inline form without any input does not keep Save from working after the sex was chosen");

        await GoAsync($"person/{AnyPersonPage().Match(page.Url).Groups[1].Value}/edit");
        foreach (var label in new[] { "Last name", "Birth name" })
        {
            await CheckAsync(async () => await page.GetByLabel(label, new() { Exact = true }).EvaluateAsync<string>(
                    "list => list.options.length > 3 ? list.options[0].value + '|' + list.options[1].value : 'too few'") == "|new",
                $"'+ New last name…' is the second entry of '{label}', before all names");
        }

        await page.GetByLabel("Father").SelectOptionAsync("new");
        await CheckAsync(async () => await inline.GetByLabel("Last name", new() { Exact = true }).Locator("option:checked").InnerTextAsync() == "Baker", "a new father is offered the birth name");
        await inline.Locator("[data-cancel]").ClickAsync();
        // Otherwise the name below could be typed into this form while it closes.
        await inline.WaitForAsync(new() { State = WaitForSelectorState.Detached });

        await page.Locator(".boxes select").Last.SelectOptionAsync("new");
        await inline.GetByLabel("First name 1").And(page.Locator("input")).FillAsync("Eva");
        await Field("Sex").First.SelectOptionAsync("Unknown");
        await SettleAsync();
        Check(await inline.CountAsync() == 1 && await inline.GetByLabel("First name 1").And(page.Locator("input")).InputValueAsync() == "Eva",
            "a new child that is being typed in stays when the sex is set to unknown");
        await inline.Locator("[data-cancel]").ClickAsync();
        await Field("Sex").First.SelectOptionAsync("Female");
        await SettleAsync();
        await page.Locator(".actions.top [data-cancel]").ClickAsync();
        await page.WaitForURLAsync(url => !url.EndsWith("/edit", StringComparison.Ordinal));
        await page.Locator(".undo-buttons .undo").ClickAsync();
        await SettleAsync();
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
        await CheckAsync(async () => await page.GetByLabel("Name").GetAttributeAsync("maxlength") == "100", "the name of a group cannot be longer than it may be stored");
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
        await CheckAsync(async () => await page.GetByText("“Opa”").CountAsync() == 1, "lists the nickname on the Groups page");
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
        // More than SignalR takes in one message by default (32 KB), in letters of several bytes.
        await notes.FillAsync(new string('ü', 100_000));
        await details.ClickAsync();
        await SettleAsync();
        await MediaTabAsync();
        await CheckAsync(async () => await notes.IsVisibleAsync() && (await notes.InputValueAsync()).Length == 100_000 && await notes.GetAttributeAsync("maxlength") == "100000",
            "very long notes do not end the connection, and cannot be longer than they may be stored");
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
        await Field("Date of birth").FillAsync("gibberish");
        await MediaTabAsync();
        await page.Locator("button[type=submit]").First.ClickAsync();
        await CheckAsync(async () => await page.Locator("p.error").GetByText("Please check the date of birth.").CountAsync() > 0
            && await details.GetAttributeAsync("aria-selected") == "true" && IsEditPage(), "so does an unclear date");

        await Field("Date of birth").FillAsync("");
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
        Check(await Place("Place of birth").EvaluateAsync<string>("list => list.selectedOptions[0].text + '|' + list.options[0].value + '|' + list.options[1].value") == "– none –||new",
            "'none' is chosen at first, and '+ New place…' comes right below it, before all places");
        await page.Keyboard.PressAsync("Escape");
        await CheckAsync(async () => await question.CountAsync() == 0 && await ask.IsVisibleAsync(), "Escape closes the assistant");

        await ask.ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Skip" }).ClickAsync();
        await CheckAsync(() => AsksAsync("Where was Ben born?"), "'Skip' goes on with the next question");
        await Place("Place of birth").SelectOptionAsync("new");
        await CheckAsync(() => FocusedAsync("INPUT"), "'+ New place…' puts the focus on its text field");
        await NewPlace("Place of birth").FillAsync("Springfield");
        await SettleAsync();
        await page.EvaluateAsync("window.__answer = false; window.__asked = 0");
        var skip = page.GetByRole(AriaRole.Button, new() { Name = "Skip" });
        var close = page.GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true });
        var leave = new (string Name, Func<Task> Do)[]
        {
            ("Escape", () => page.Keyboard.PressAsync("Escape")), ("'Skip'", () => skip.ClickAsync()), ("'Close'", () => close.ClickAsync()),
            ("another page", () => page.Locator(".header nav a[href=groups]").ClickAsync()),
        };
        for (var i = 0; i < leave.Length; i++)
        {
            await leave[i].Do();
            await SettleAsync();
            await CheckAsync(async () => await AskedAsync() == i + 1 && await AsksAsync("Where was Ben born?") && await NewPlace("Place of birth").InputValueAsync() == "Springfield",
                $"{leave[i].Name} asks before a place that was not saved is lost, and No keeps it");
        }

        await CheckAsync(AsksBeforeClosingAsync, "so does the browser before the tab is closed");
        var undo = page.Locator(".undo-buttons .undo");
        await CheckAsync(async () => (await undo.GetAttributeAsync("title"))!.Contains("please save or close the form first", StringComparison.Ordinal), "undo is off, as it would lose the place too");
        await page.EvaluateAsync("window.__answer = true");
        await skip.ClickAsync();
        await CheckAsync(async () => await page.GetByText("That was the last question.").IsVisibleAsync() && await undo.IsEnabledAsync(), "Yes skips the question, and undo is on again");
        await page.EvaluateAsync("window.__answer = false; window.__asked = 0");
        await close.ClickAsync();
        await ask.ClickAsync();
        await skip.ClickAsync();
        await CheckAsync(async () => await AsksAsync("Where was Ben born?") && await AskedAsync() == 0, "without a place nothing is asked");
        await TypeNewPlaceAsync("Place of birth", "Springfield");
        await NewPlace("Place of birth").FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await CheckAsync(async () => await page.GetByText("That was the last question.").IsVisibleAsync()
            && await page.Locator("tr", new() { HasTextString = "Ben" }).GetByText("Springfield").CountAsync() == 1,
            "Enter saves the answer, and the list shows it at once");
        await page.GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();

        await CheckAsync(async () => await ask.TextContentAsync() == "Ask for missing places (1)", "the skipped question is still open");
        await ask.ClickAsync();
        await Place("Place of birth").SelectOptionAsync(new SelectOptionValue { Label = "Springfield" });
        await SettleAsync();
        await save.ClickAsync();
        await CheckAsync(async () => await page.Locator("td", new() { HasTextString = "Springfield" }).CountAsync() == 2, "the place typed before can be chosen for the next one");
        await page.GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();
        await CheckAsync(async () => await ask.CountAsync() == 0, "nothing is offered once no place is missing");

        await page.Locator(".undo-buttons .undo").ClickAsync();
        await CheckAsync(async () => await ask.CountAsync() == 1 && await ask.TextContentAsync() == "Ask for missing places (1)", "undo takes back an answer");
    }
}
