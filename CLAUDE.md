# Ahnenbaum

Shows all ancestors of a person (see README.md).

## Details by area

The rest is in `.claude/rules/`. Each file is loaded when files of its area are read; read it yourself before planning a change there, and keep it up to date with the code:

- `data.md`: migrations, people, names, dates, spouses, groups and nicknames, undo and redo
- `forms.md`: the forms, drafts of new people, unsaved changes, Escape
- `photos.md`: photo files, main photo, EXIF data
- `family-view.md`: the tree, its options, zoom, hover texts, printing, wedding jubilees
- `import-export.md`: JSON, GEDCOM, database backup and restore, OneDrive
- `desktop.md`: Electron, packages, releases on GitHub
- `guide.md`: the guide for users, `docs/Guide.pdf`, `Anleitung.pdf` and `Vejledning.pdf`

## Commands

- Build: `dotnet build`
- Test: `dotnet test`
- Browser tests (after `dotnet build`; needs Chrome): `dotnet run --project tests/Ahnenbaum.BrowserTests --no-build`
  only one group of checks, to try out a change: `... --no-build -- map` (part of its name, see `BrowserTest.RunAsync`)
- Pictures of the READMEs (`docs/pictures`, after `dotnet build`; needs Chrome): `dotnet run --project tests/Ahnenbaum.BrowserTests --no-build -- pictures`
- Run: `dotnet run --project src/Ahnenbaum.Web --launch-profile http` → http://localhost:5096 (`/start` also opens the browser, without `razorHelper`; `/start_helper` with it)
- New migration after a model change: `dotnet ef migrations add <Name> --project src/Ahnenbaum.Web --output-dir Data/Migrations` (`dotnet tool restore` first)
- With a separate DB: `... -- --Database:Path=/path/to/test.abdb`

## Code

- Blazor Web App (.NET 11, Interactive Server) in `src/Ahnenbaum.Web`, tests (xUnit) in `tests/Ahnenbaum.Tests`.
  `tests/Ahnenbaum.BrowserTests` (Playwright, a console program, not run by `dotnet test`) starts the app on a free port with a temporary database
  and clicks through it in a headless Chrome, for what only a browser shows (JavaScript, focus); `window.confirm` is replaced there, so no dialog opens.
  Its groups of checks run at the same time, each with its own app and database (`BrowserTest.RunAsync`): a check may only rely on earlier ones of its group. The checks are in `BrowserTest.<topic>.cs`.
  An error in the log of the app or in the browser fails the group; add one that a check causes on purpose to `expectedErrors`.
  Add a check there when changing such behavior.
  No headless browser or test app may stay behind: `TestApp` stops its apps also when a run is interrupted, and the next run removes what a killed one left.
  After browser tests or screenshots, check that none of those started for them is still running, and stop only these (VS Code has a `--headless` process of its own).
- For C# code, prefer the language server (LSP tool) over text search to find definitions and usages; it also finds usages in `.razor` files.
- The setting `razorHelper` (off by default, on in the launch profiles) shows at the mouse only the unique name of the element under it, such as `Family:42` (no tooltips or hover texts then; the box with the large photos still opens and has the name in it),
  the line in the `.razor` file where it is written (`Family:42.2` for the second on a line): the user names elements that way. The line is that of the running build.
  `RazorNames.targets` adds the names by compiling copies of the `.razor` files from `obj/razor-names`; a compile error names the copy, fix the source.
- Code is in English. The UI is translated: English (default), German and Danish.
  Texts go through `IStringLocalizer<SharedResource>` (`@L["English text"]` in components); the English text is the key,
  German and Danish live in `src/Ahnenbaum.Web/Resources/SharedResource.de.resx` and `SharedResource.da.resx`. `SharedResource.en.resx` only has the few keys that say more than the English text
  (e.g. "Cousin (female)", which is "Cousine" in German, or "Mother's mother", which is "Mormor" in Danish). Every new UI text needs an entry in both
  (`LocalizationTests` fails otherwise, also for one that is no longer used). Messages from the services are keys too: the tests take every whole sentence in their code for one, except in exceptions and the log.
  The language picker in the title bar sets the culture cookie via `GET /culture/set`; without it the browser language is used.
  A new language needs its resource file, an entry, flag and guide in `Localization.cs` (and `guides` in `electron/main.js`), its month names and date words in `Data/GedcomDate.cs`
  (the forms show dates in the UI language and read them back) and the question about unsaved changes in `electron/main.js`.
  Flags are pictures in `wwwroot/flags`: Windows has no flag emojis.
- The UI has three styles, "Standard" (`wwwroot/app.css`), "Gothic" and "Rainbow" (`wwwroot/gothic.css` and `rainbow.css` on top of it, each only with its `<html data-style="…">`), chosen in the menu "Style" and kept in a cookie
  (`Services/UiStyle.cs`, `wwwroot/ui-style.js`). The oak leaves and ornaments of "Gothic" are backgrounds from `wwwroot/ornaments`, not shown when printing the tree. Use the color variables of `app.css` for new parts of the UI, and look at them in all styles.
- The unit tests open databases with `TestFactory`. `AllDataTests` fills every column of every table: after a new column it fails until the column is filled there,
  and then wherever saving, export, import or undo forget it.
- All .NET analyzers and the code style rules run in every build (`Directory.Build.props`); `.editorconfig` lists the rules that are off, with the reason.
  The build has no warnings: fix new ones, or switch a rule off there only with a reason.
  Bodies of `if`, `else`, loops and `using (…)` always get curly braces; the build checks this only in `.cs` files (IDE0011), so mind it in `.razor` files.
- Give everything in C# the smallest scope that works: `private` if only its own class uses it (also constants and nested types, which are then `sealed`), no setter if nothing sets it.
  No analyzer checks this for `public` members. Look for uses in the `.razor` files and the tests too.
  These stay `public`: component parameters, `[JSInvokable]` methods, properties that EF Core or JSON reads and writes (the types for JSON may be private), test classes and test methods. Classes that are not nested may be `public` (CA1515 is off).
- Version `<major>.<minor>.<number of commits>`: the build counts the commits (`SetVersionFromCommits` in `Ahnenbaum.Web.csproj`), so every commit
  increases it without editing a file; only `VersionMajorMinor` is changed by hand (it was 1.0 up to 1.0.66, then 0.0). Shown in the title bar (`Services/AppVersion.cs`).
  A build made before a commit still shows the old number.

## Data

- People are added in the UI and stored via EF Core in SQLite,
  by default `~/Ahnenbaum/ahnenbaum.abdb` in the user's home folder, outside the repo (setting `Database:Path`); its backups are saved next to it.
  Up to 1.0.42 the extension was `.db`: at startup `Data/DatabaseFile.cs` renames such a file if there is no `.abdb` one yet, and a restore accepts both names in the zip.
- Every schema change needs a new migration; never edit an applied one. Real data exists.
- Keep `src/Ahnenbaum.Web/Data/DatabaseDescription.md` up to date whenever the format of the `.abdb` file changes, also if only the meaning of stored values does:
  it is the description of the format stored next to the database and in the backups.
- Every write from a page must run inside `History.RecordAsync`, otherwise undo misses it; a new table must be added to `ChangeHistory.Tables`.
- Queries for people must `Include` both last names (`PersonService.WithNames`).
- Bump `JsonTree.CurrentVersion` when the format of the JSON dump changes.
- Set `Backup:OneDrivePath` to a test folder whenever trying out a backup or export, so that no test data lands in the real OneDrive.

## Working together

- Talk to the user in English.
- Search with ripgrep (`rg`, or the Grep tool), not `grep`.
- `README.md` has a German and a Danish translation, `README.de.md` and `README.da.md`: change all three together. Their pictures are in `docs/pictures`, in each language, and show only made-up people.
- Take and check these pictures only as a step of `/check`, not after each change or before a commit: that takes too long. `ReadmePictures.cs` imports the made-up family
  `tests/Ahnenbaum.BrowserTests/Pictures/family.json` and hides the version number, so a file only changes if the look did. Look at the changed ones before committing.
- Always work directly on `main`, see `.claude/rules/develop-on-main.md` (always loaded).
- Commit and push always go together: ask the user once before committing, and on their go-ahead commit and push to `origin` right away.
  `/push_commit` does both, and typing it is the go-ahead. Follow its steps also when the user agrees to a commit in other words.
- While working on a change, run only the tests it affects: `dotnet test --filter "FullyQualifiedName~<class>"` and the matching group of browser tests.
  Run all of them once, when everything is finished and before it is committed ("Build and test" of `.claude/skills/check/SKILL.md`). Never run the browser tests next to other tests.
- After each change to the app, once it is built and tested, restart the running app (http://localhost:5096) without asking, so that the user sees it right away.
- Run git as plain commands, one per call, the way the user would type them (`git status`, `git add -A`, `git commit -m "..."`, `git push`):
  no `cd ... &&` in front, no chaining, pipes, redirects or heredocs, no scripts around them.
- Browser tests must not open save or file dialogs on the user's screen. Before clicking an export or backup button, block the download in the page
  (`navigation.addEventListener('navigate', e => { if (new URL(e.destination.url).pathname.startsWith('/export/')) e.preventDefault(); })`,
  again after each page load) and check the file itself with `curl`. Replace `window.showSaveFilePicker` too, as `BrowserTest.SaveDialog` does. Give file inputs their file directly instead of clicking them.
- Keep helper scripts in `scripts/`, not in a temporary folder, and add what was done to `log.txt` (date and time, what changed, the safety copy, test results). Both name real people and are ignored by git: never commit them.
- Never commit real family data, especially of living people. Use made-up data for tests.
