---
paths:
  - "src/Ahnenbaum.Web/Components/ImportExportMenu.razor"
  - "src/Ahnenbaum.Web/Components/Pages/Import.razor"
  - "src/Ahnenbaum.Web/Components/Pages/Restore.razor"
  - "src/Ahnenbaum.Web/Services/BackupService.cs"
  - "src/Ahnenbaum.Web/Services/FirstStart.cs"
  - "src/Ahnenbaum.Web/Services/Json*.cs"
  - "src/Ahnenbaum.Web/Services/Gedcom*.cs"
  - "src/Ahnenbaum.Web/Endpoints.cs"
  - "src/Ahnenbaum.Web/wwwroot/save-as.js"
  - "src/Ahnenbaum.Web/wwwroot/menus.js"
  - "tests/Ahnenbaum.Tests/BackupServiceTests.cs"
  - "tests/Ahnenbaum.Tests/Json*"
  - "tests/Ahnenbaum.Tests/Gedcom*"
---

# Import, export, backup and restore

- Exports, imports, backup and restore are in the "Import / Export" menu of the title bar (`Components/ImportExportMenu.razor`, a `<details class="menu">` closed by `wwwroot/menus.js`).
  It offers exports and the backup only when there are people, so that an empty backup never replaces a good one.
  Each export (GEDCOM, JSON, database backup) has two targets. "Folder …" is a link with `data-save-as`: `wwwroot/save-as.js` opens the browser's save dialog (`showSaveFilePicker`,
  Chrome and Edge only; elsewhere the link is an ordinary download), removes the empty file that the dialog made if saving fails, and reports back to the menu.
  While a file is saved, read, imported or restored, `Components/Busy.razor` shows a moving bar (how long it takes is not known). "OneDrive" writes `ahnenbaum.ged`/`.json`/`.zip` to the OneDrive folder, replacing the last one
  (`BackupService.WriteToOneDriveAsync`). Only without such a folder, or when that fails, the file is downloaded instead.
  The pages `/import` and `/restore` each take a file from a folder (sent by the browser) or the one in OneDrive.
- JSON dump of all data: `GET /export/json`, nested by ancestors (`Services/JsonTree.cs` with `.Writing.cs` and `.Reading.cs`, format version 9):
  `people` lists everyone without children, each with nested `father`/`mother`. Database ids are not written:
  people pointed to again (parents of siblings, spouses) get a file-only `"key"`, used by `{"ref": key}` and a marriage's `"spouse"`.
  Last names are text; marriages (in the first spouse, with their own `photos`), the `photos` (base64, the main one first), the person's `groups` and `nicknames` (by group name) sit inside the person,
  `groups` at the top lists all group names. An import numbers everyone anew. Photos of a file written by hand may lack their times or share one: the import gives each its own.
  The page `/import` reads this format and versions 2 (all first names in one text), 3 (no main first name), 4 (no groups), 5 (at most one `photo`), 6 (no levels of certainty), 7 (no photos of marriages) and 8 (no dates of photos), flattens it, checks it completely (`Services/JsonDumpCheck.cs`) and then replaces
  all data in one transaction, after a backup like `ahnenbaum.before-Import-2026-12-21-153000.abdb`.
  Bump `JsonTree.CurrentVersion` when the format changes. The app must not store what the import refuses (lengths, names that differ only in case).
- The app answers only to `localhost`, `127.0.0.1` and `[::1]` (`AllowedHosts` in `appsettings.json`), so that no website can read the exports by DNS rebinding.
- "Database backup" in that menu (`Services/BackupService.cs`) is the database with the description of its format (`ahnenbaum.abdb.md`) and its photo files (`images/…`, uncompressed) as a zip file (`GET /export/database`). The setting `Backup:OneDrivePath` overrides
  where it is looked for: always set it to a test folder when trying this out, so that no test data lands in the real OneDrive.
- "Restore database" (page `/restore`) checks such a zip (integrity, known migrations; people whose photo file is missing are named, but do not stop it) and brings it up to the current schema in a temporary folder
  (older zips with the photos inside the database get them written out there), copies the photo files that are new into `images` (one whose name another picture has there gets another name, as existing files are never overwritten; so does one whose name this system takes for that of another photo in the zip; a backup with a photo name that is none, e.g. a path, is refused), then replaces the contents of the live database after keeping it as e.g. `ahnenbaum.before-Restore-2026-12-23-153000.abdb`.
- If the folder of the database was missing or empty as the app started (`Services/FirstStart.cs`, looked at in `Program.cs` before anything is created there; `.DS_Store` and the like do not count),
  the start page asks whether to restore a backup (`/restore`) or to create a new database, as long as there are no people and nothing was chosen. An unanswered question is not asked again after a restart, as the folder has a database then.
- GEDCOM 5.5.1 export of all people: `GET /export/gedcom` (`Services/GedcomExporter.cs`); typed dates are parsed by `Data/GedcomDate.cs`; a level of certainty becomes a `NOTE` below its name or event. There is no import yet.
