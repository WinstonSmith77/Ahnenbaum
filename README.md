English | [Deutsch](README.de.md)

# Ahnenbaum
Shows all ancestors of a person.

## Run

```bash
dotnet run --project src/Ahnenbaum.Web --launch-profile http
```

Then open http://localhost:5096. The UI is in English or German (picker in the title bar).

### Desktop version

`pwsh .claude/skills/deploy/deploy.ps1` (or `/deploy` in Claude Code) creates packages in `artifacts/deploy` that run without .NET installed
(only one of them with `-Rid win-x64` or `-Rid osx-arm64`, or `/deploy-win-x64` or `/deploy-osx-arm64`):

- Windows (x64): unpack the zip and double-click `Ahnenbaum.exe`.
- macOS (Apple Silicon): unpack the `.tar.gz`, move `Ahnenbaum.app` to Applications, run `xattr -dr com.apple.quarantine /Applications/Ahnenbaum.app` once, then double-click it.

It opens in a window of its own, for which it uses Edge or Chrome; closing the window ends it.

## Features

- People with several first names, last and birth names, dates (also vague ones like "about 1850"), places, notes and photos.
- Parents, spouses (with marriage and divorce) and children.
- The person page lists all ancestors, numbered by the Ahnentafel system.
- The family view draws everyone connected as a tree. It can hide in-laws, show only the ancestors, label relationships ("Uncle · 3"),
  mark wedding jubilees, zoom and print.
- Groups give people nicknames, e.g. the grandchildren call Hans "Opa".
- Undo and redo of saved changes (Ctrl/⌘ + Z).

## Data

Everything is stored locally, in the folder `ahnenbaum` in your home folder:

- `ahnenbaum.abdb`: the SQLite database.
- `images/`: the photos, as JPEG files.
- `ahnenbaum.before-….abdb`: safety copies made before updates, imports and restores.

Use another database with `-- --Database:Path=/path/to/file.abdb`; its photos then go into an `images` folder next to it.

## Backup

**Database backup** in the "Import / Export" menu saves the database and its photos as one zip file: with **Folder …** in a folder you choose,
with **OneDrive** as `ahnenbaum.zip` in your OneDrive folder, replacing the last one (it is downloaded if there is no such folder).
**Restore database** brings a backup back from either place, after keeping the current data as a safety copy.

## Export and import

Like the backup, both exports go to a folder you choose or to OneDrive (as `ahnenbaum.ged` and `ahnenbaum.json`).
Choosing the folder needs Chrome or Edge; other browsers download the file as usual.

- **Export GEDCOM** saves everyone as a GEDCOM 5.5.1 file (`.ged`), which most genealogy programs can import.
- **Export JSON** saves all data, photos included, as one file; **Import JSON** reads such a file from a folder or OneDrive and replaces all data.

The exported files contain all recorded data, including that of living people, so be careful when sharing them.
