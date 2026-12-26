# Ahnenbaum

Shows all ancestors of a person (see README.md).

## Status

- Blazor Web App (.NET 11, Interactive Server) in `src/Ahnenbaum.Web`, tests (xUnit) in `tests/Ahnenbaum.Tests`.
  `tests/Ahnenbaum.BrowserTests` (Playwright, a console program, not run by `dotnet test`) starts the app on a free port with a temporary database
  and clicks through it in a headless Chrome, for what only a browser shows (JavaScript, focus); `window.confirm` is replaced there, so no dialog opens.
  Its groups of checks run at the same time, each with its own app and database (`BrowserTest.RunAsync`): a check may only rely on earlier ones of its group.
  Add a check there when changing such behavior.
- Code is in English. The UI is translated: English (default) and German.
  Texts go through `IStringLocalizer<SharedResource>` (`@L["English text"]` in components); the English text is the key,
  German lives in `src/Ahnenbaum.Web/Resources/SharedResource.de.resx`. `SharedResource.en.resx` only has the few keys that say more than the English text
  (e.g. "Cousin (female)", which is "Cousine" in German). Every new UI text needs a German entry there
  (`LocalizationTests` fails otherwise). Error messages from `PersonService` are keys too.
  The language picker in the title bar sets the culture cookie via `GET /culture/set`; without it the browser language is used.
  Flags are pictures in `wwwroot/flags`: Windows has no flag emojis.
- People are added in the UI and stored via EF Core in SQLite,
  by default `~/ahnenbaum/ahnenbaum.abdb` in the user's home folder, outside the repo (setting `Database:Path`); its backups are saved next to it.
  Up to 1.0.42 the extension was `.db`: at startup `Data/DatabaseFile.cs` renames such a file if there is no `.abdb` one yet, and a restore accepts both names in the zip.
- The schema is managed with EF Core migrations (`src/Ahnenbaum.Web/Data/Migrations`), applied at startup by `Data/DatabaseMigrator.cs`.
  It also adopts databases created by the old `EnsureCreated` (no history table) by marking the migrations their tables already match.
  Before applying new migrations to an existing file it saves a copy next to it, e.g. `ahnenbaum.before-AddLastNames.abdb`.
- Every schema change needs a new migration; never edit an applied one. Real data exists.
- Data model: `Person` with `FatherId`/`MotherId`.
- Dates are stored as GEDCOM date values ("12 MAR 1850", "ABT 1850", "BET 1850 AND 1860"), see `Data/GenealogyDate.cs`:
  `PersonService` converts typed text on save and refuses unclear dates (an old unclear value may stay unchanged);
  the UI shows them translated (`GenealogyDate.Format`, words like "about {0}" are resource keys).
  At startup `DatabaseMigrator.NormalizeDates` converts older dates (backup `ahnenbaum.before-NormalizeDates.abdb` first);
  unclear ones are kept and listed on the start page.
- First names are a list per person (`Person.FirstNames`, a JSON array in the column), edited one field each in `Components/FirstNamesInput.razor`.
  `Person.FirstName` is all of them in one text (not stored; not usable in database queries).
  One of them is the main one, chosen with the star (`Person.MainFirstName`, null for the first one). The family view shows that one and the last name in bold
  (`Person.ShortName`), below it in small text all first names if there are several and on a line of its own the birth name ("née Doe"), and the complete name in the hover text.
- Last names live in the `LastNames` table (unique, case-insensitive); `Person.LastNameId` and `Person.BirthNameId` point to it.
  The person form picks them from a dropdown (`Components/LastNameSelect.razor`) with "+ New last name…" for new ones.
  Queries must `Include` both names (`PersonService.WithNames`), otherwise `FullName` lacks the last name.
- Spouses: `Marriage` links `Person1Id` and `Person2Id` (with date, place, divorce); it is deleted together with either spouse.
  In the GEDCOM export a marriage joins the `FAM` of the couple's children, or gets a `FAM` of its own.
- The person form has Spouses and Children boxes (`Components/PeoplePicker.razor`), applied on save by
  `PersonService.SetSpousesAsync` / `SetChildrenAsync`; the Spouse box takes only one (`Max="1"`; people who already have several keep them), a new child gets the person as father or mother by their sex.
- Undo and redo (`Components/UndoButtons.razor` in the title bar, `wwwroot/undo.js` for Ctrl/⌘ + Z) take back saved changes, one press of Save or Delete at a time.
  `Services/ChangeHistory.cs` (singleton, in memory: gone after a restart, at most 50) compares the tables before and after and writes the changed rows back.
  Every write from a page must run inside `History.RecordAsync`; a new table must be added to `ChangeHistory.Tables`. Import and restore clear it, as they keep a backup file.
  The buttons are off while a form is open. Afterwards `MainLayout` builds the page anew by its `@key`.
- The person and marriage forms ask before leaving with unsaved changes (`Components/UnsavedChangesGuard.razor`, a `NavigationLock`):
  each form compares `State()` with the state it was opened with, and leaves through `Leave(url)` after saving or deleting.
  Escape clicks the Cancel button marked `data-cancel` (`wwwroot/cancel.js`): that of an inline `NewPersonForm` the focus is in, else the page's;
  an open menu takes Escape first (`menus.js` calls `preventDefault`).
  Inline `NewPersonForm`s report typed input that was not added yet through the cascading `PendingInput`.
- After Save, Cancel or Delete an edit form returns to the view it was opened from (`Services/LastView.cs`, noted by `MainLayout`), e.g. the family tree;
  only a new person is shown on their own page.
- The person form has two tabs: Details (names, dates, relatives, nicknames) and Media (photos and notes), both always in the page and only `hidden`,
  so that switching keeps all input. It opens on Details; a refused Save switches to the tab with the problem (undecided photo → Media, first name → Details).
- "+ New person…" in the Father/Mother dropdowns (`Components/ParentsInput.razor`) and both boxes opens `Components/NewPersonForm.razor` inline.
  The new people are drafts with negative ids in `PersonEdit` until Save, which creates them first (`SaveDraftsAsync`).
- Photos: any number of JPEGs per person, each a file in the folder `images` next to the database, named `<personId>-<UpdatedAt ticks>.jpg` (`Data/PhotoFiles.cs`);
  the `Photos` table (`PersonPhoto`: `Id`, `PersonId`, `UpdatedAt`, `Position`; deleted with the person) holds no image. Person and `UpdatedAt` name the file and are unique;
  `PersonService.SetPhotosAsync` gives each new photo its own time. The photo with the lowest `Position` is the main one, shown in the family view.
  Files are never changed: a new photo gets a new file,
  and a removed one stays until the next start, so that undo and the safety copies can point back to it. At startup `PhotoFiles.DeleteUnused` deletes the files
  that neither the database nor any other `.abdb`/`.db` file next to it uses (none if one of them cannot be read).
  Up to 0.0.84 the photos were blobs in that table: before the migration `MovePhotosToFiles` drops the column, `DatabaseMigrator` writes them out as files;
  up to 0.0.87 a person had at most one photo (key `PersonId`, migration `AllowSeveralPhotos`).
  Edited in the person form (`Components/PhotoInput.razor`, its state in `PhotoChoice`; applied on Save): several files at once (max 5 MB each, checked by the JPEG signature),
  removed with ×, reordered with ← →, the star moves one to the front as main photo. Served by `GET /photos/{photoId}?v=<ticks>` (`PhotoInfo.Url`).
  The person page shows the main photo large and, if there are several, miniatures of all below it; a click on one shows it large.
  The family view cards show the main photo as a miniature, which grows on hover (`PersonService.GetMainPhotosAsync`).
  When a photo was taken (or else scanned) is read from its EXIF data (`Services/JpegDate.cs`), not stored in the database but kept in memory per photo file (`Services/PhotoDateCache.cs`),
  part of `PhotoInfo.Created`, and shown when hovering over the picture,
  apart from the text of the person: in the family view as a caption right below the enlarged picture, on the person page at the mouse.
  On the Media tab hovering over a photo shows what its file says about itself (`Components/PhotoMetadataText.cs`, in `data-hover`): when taken (with time) or scanned, camera,
  software, GPS position, size in pixels (turned by the EXIF orientation) and bytes; read by `Services/JpegMetadata.cs`
  (which `JpegDate` also uses) from new photos directly and from saved ones by `PersonService.GetPhotoDetailsAsync`.
  Each chosen photo without such a date shows a warning in the person form and is only added after "Use it anyway"; Save refuses until each is decided.
- Groups (`PersonGroup`, table `Groups`, unique name ignoring case) have members (`GroupMember`) and give people nicknames (`Nickname`, at most one per group and person,
  e.g. the grandchildren call Hans "Opa"); both are deleted with their group or person (`Services/GroupService.cs`). The page `/groups` lists them,
  `/groups/new` and `/groups/{id}/edit` edit name and members; the nicknames are entered in the person form, one field per group (`Components/NicknamesInput.razor`).
  The family view uses the nicknames of the groups the selected person belongs to (`GroupService.GetNicknamesUsedByAsync`, joined by " / " if they differ),
  between main first name and last name on the cards: Sven „Opa“ Meyer (`Person.ShortNameWith`).
  The person form refuses different nicknames from two groups that share a member (`GroupService.FindNicknameConflictAsync`, the same one ignoring case is fine),
  the group form refuses new members who would see two different nicknames that way (`FindMemberConflictAsync`; members already in the group are not checked).
- The person page lists the ancestors as a table; the only tree is the family view.
- Ancestors are numbered by the Ahnentafel (Kekulé) system (`Services/Pedigree.cs`).
- Family view `/family/{id}` (`/family` = first person entered, linked in the title bar): everyone connected via parents, children and marriages,
  laid out by generation in `Services/FamilyGraph.cs` (barycenter ordering, couples side by side).
  All cards share one width, wide enough for the longest bold name with its nickname (170 to 320 px, estimated from the letters by `FamilyGraph.CardWidthFor`).
  When the layout changes, the cards (keyed by person) move and change their width with a CSS transition; lines and rings are drawn anew and fade in afterwards.
  The "In-laws" checkbox hides the families of people who married in, but not these spouses themselves (`FamilyGraph.WithoutInLaws`), and fits the tree again.
  "Ancestors only" shows just the person with their parents, grandparents and so on (`FamilyGraph.OnlyAncestors`); "In-laws" is disabled meanwhile.
  "Relationship" labels each card with the relationship to the selected person and its degree, e.g. "Uncle · 3" (`Services/Kinship.cs`; the names are resource keys).
  These choices (`Services/FamilyViewOptions.cs`, scoped to the circuit) are also kept in a session cookie, so that they survive a reload such as a change of language.
  "Print" (`wwwroot/print.js`) prints it landscape, scaled to the page width (`--print-scale`), without navigation (`@media print` in app.css).
  Each marriage line carries two golden rings (`GraphRing`, with a gradient as shine; grey and struck through after a divorce) with the marriage as tooltip.
- Wedding jubilees (`Services/WeddingJubilee.cs`: 25, 30, 40, 50, 60, 65, 70, 75 years): the highest one reached before the first death, a divorce
  or today, as a colored badge ("50", or "50+" if the marriage lasted longer) at the rings and on the person page, and in the marriage texts. Vague dates count only as far as certain
  (`GenealogyDate.Range`); with an unknown end (undated divorce, or a spouse who must be dead without a date) none is shown.
- JSON dump of all data: `GET /export/json`, nested by ancestors (`Services/JsonTree.cs`, format version 6):
  `people` lists everyone without children, each with nested `father`/`mother`. Database ids are not written:
  people pointed to again (parents of siblings, spouses) get a file-only `"key"`, used by `{"ref": key}` and a marriage's `"spouse"`.
  Last names are text; marriages (in the first spouse), the `photos` (base64, the main one first), the person's `groups` and `nicknames` (by group name) sit inside the person,
  `groups` at the top lists all group names. An import numbers everyone anew.
  The page `/import` reads this format and versions 2 (all first names in one text), 3 (no main first name), 4 (no groups) and 5 (at most one `photo`), flattens it, checks it completely (`Services/JsonDump.cs`) and then replaces
  all data in one transaction, after a backup like `ahnenbaum.before-Import-2026-12-21-153000.abdb`.
  Bump `JsonTree.CurrentVersion` when the format changes.
- Exports, imports, backup and restore are in the "Import / Export" menu of the title bar (`Components/ImportExportMenu.razor`, a `<details class="menu">` closed by `wwwroot/menus.js`).
  It offers exports and the backup only when there are people, so that an empty backup never replaces a good one.
  Each export (GEDCOM, JSON, database backup) has two targets. "Folder …" is a link with `data-save-as`: `wwwroot/save-as.js` opens the browser's save dialog (`showSaveFilePicker`,
  Chrome and Edge only; elsewhere the link is an ordinary download) and reports back to the menu. "OneDrive" writes `ahnenbaum.ged`/`.json`/`.zip` to the OneDrive folder, replacing the last one
  (`BackupService.WriteToOneDriveAsync`). Only without such a folder, or when that fails, the file is downloaded instead.
  The pages `/import` and `/restore` each take a file from a folder (sent by the browser) or the one in OneDrive.
- "Database backup" in that menu (`Services/BackupService.cs`) is the database with its photo files (`images/…`, uncompressed) as a zip file (`GET /export/database`). The setting `Backup:OneDrivePath` overrides
  where it is looked for: always set it to a test folder when trying this out, so that no test data lands in the real OneDrive.
- "Restore database" (page `/restore`) checks such a zip (integrity, known migrations, a file for every photo) and brings it up to the current schema in a temporary folder
  (older zips with the photos inside the database get them written out there), copies the photo files that are new into `images`, then replaces the contents of the live database after keeping it as e.g. `ahnenbaum.before-Restore-2026-12-23-153000.abdb`.
- The family view zooms (`Components/ZoomControls.razor`, `wwwroot/zoom.js`: buttons, Fit, Ctrl/⌘ + wheel, pinch); the level is a CSS variable on `<html>`
  (`--zoom-family`), so re-rendering never resets it. The tree is fitted into the window whenever it opens, so no level is kept. Printing ignores the zoom.
- In the family view hovering over a person shows birth, death, marriages and the start of the notes (`Components/PersonHoverText.cs`).
  These texts, those of the rings and of the pictures are in `data-hover`, shown large by `wwwroot/hover-text.js`: the size of a `title` tooltip cannot be changed.
- In the family view a double click on a person opens their edit form: cards carry `data-edit-url`,
  handled by `wwwroot/tree-clicks.js`, which delays the single click briefly to tell the two apart.
- Version `<major>.<minor>.<number of commits>`: the build counts the commits (`SetVersionFromCommits` in `Ahnenbaum.Web.csproj`), so every commit
  increases it without editing a file; only `VersionMajorMinor` is changed by hand (it was 1.0 up to 1.0.66, then 0.0). Shown in the title bar (`Services/AppVersion.cs`).
  A build made before a commit still shows the old number.
- All .NET analyzers and the code style rules run in every build (`Directory.Build.props`); `.editorconfig` lists the rules that are off, with the reason.
  The build has no warnings: fix new ones, or switch a rule off there only with a reason.
  Bodies of `if`, `else`, loops and `using (…)` always get curly braces; the build checks this only in `.cs` files (IDE0011), so mind it in `.razor` files.
- GEDCOM 5.5.1 export of all people: `GET /export/gedcom` (`Services/GedcomExporter.cs`); typed dates are parsed by `Services/GedcomDate.cs`. There is no import yet.
- Desktop version, made by `/deploy` (`.claude/skills/deploy/deploy.ps1`, into `artifacts/deploy`): `Ahnenbaum.exe` (one file plus `wwwroot`) and `Ahnenbaum.app`, without .NET installed.
  `/deploy-win-x64` and `/deploy-osx-arm64` make only one of them (`deploy.ps1 -Rid …`); a new platform needs an entry in `$targets` and `-Rid` there and such a skill.
  The build property `DesktopApp` sets the switch `Ahnenbaum.Desktop` (`DesktopApp.IsEnabled`); without it nothing of this runs.
  `Services/DesktopApp.cs` listens on a free port of 127.0.0.1, opens Edge or Chrome as an app window (`--app`, with a browser profile of its own) and ends the app when the last window is closed:
  on Windows when that browser process ends, on macOS (where the browser runs on) and in the default browser after 20 s without a connection (`Services/OpenWindows.cs`).
  `Services/DesktopFolder.cs`: profile, `error.txt`, `running.lock` (locked by the running app; a second start only opens another window of it) and `running.txt` (its address) in the folder for local app data.
  Settings for tests: `Desktop:Folder`, `Desktop:BrowserArguments` (e.g. `--headless=new`). The icon is drawn in `icon.svg`; `icon.ico`, `icon.icns` and `wwwroot/icon.png` are made from it.
- Electron prototype (macOS only) in `electron/`, see its README: `main.js` starts the desktop version with `Desktop:Shell=true`; then `DesktopApp` opens no browser
  but prints its address (`TellShell`) and ends when its standard input does, that is with Electron.
  `/deploy-electron-osx-arm64` packs it into `artifacts/electron` (`package.mjs`) and tries it out (`try.mjs`).

## Commands

- Build: `dotnet build`
- Test: `dotnet test`
- Browser tests (after `dotnet build`; needs Chrome): `dotnet run --project tests/Ahnenbaum.BrowserTests --no-build`
- Run: `dotnet run --project src/Ahnenbaum.Web --launch-profile http` → http://localhost:5096
- New migration after a model change: `dotnet ef migrations add <Name> --project src/Ahnenbaum.Web --output-dir Data/Migrations` (`dotnet tool restore` first)
- With a separate DB: `... -- --Database:Path=/path/to/test.abdb`

## Notes

- Talk to the user in Englisch.
- `README.md` has a German translation, `README.de.md`: change both together.
- Commit and push always go together: ask the user once before committing, and on their go-ahead commit and push to `origin` right away.
- After each change to the app, once it is built and tested, restart the running app (http://localhost:5096) without asking, so that the user sees it right away.
- Run git as plain commands, one per call, the way the user would type them (`git status`, `git add -A`, `git commit -m "..."`, `git push`):
  no `cd ... &&` in front, no chaining, pipes, redirects or heredocs, no scripts around them.
- Browser tests must not open save or file dialogs on the user's screen. Before clicking an export or backup button, block the download in the page
  (`navigation.addEventListener('navigate', e => { if (new URL(e.destination.url).pathname.startsWith('/export/')) e.preventDefault(); })`,
  again after each page load) and check the file itself with `curl`. Replace `window.showSaveFilePicker` too, as `BrowserTest.SaveDialog` does. Give file inputs their file directly instead of clicking them.
- Never commit real family data, especially of living people. Use made-up data for tests.

