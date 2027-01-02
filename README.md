English | [Deutsch](README.de.md) | [Dansk](README.da.md)

# Ahnenbaum
Shows all ancestors of a person.

![The family tree of a made-up family, with photos, wedding rings and relationships](docs/pictures/tree-en.png)

| Person page with all ancestors | The style "Gothic" |
| --- | --- |
| ![The page of a person with their dates, photo and list of ancestors](docs/pictures/person-en.png) | ![The same family tree in the style of an old German book](docs/pictures/gothic-en.png) |

The map with the places of births, marriages and deaths:

![A map with the made-up places and the list of what happened at one](docs/pictures/map-en.png)

The people in the pictures are made up, and so are their places. Map: © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright).

## Run

```bash
dotnet run --project src/Ahnenbaum.Web --launch-profile http
```

Then open http://localhost:5096. The UI is in English, German or Danish (picker in the title bar).
The menu "Style" next to it switches to two other styles: "Gothic", that looks like an old German book
(font: UnifrakturMaguntia, SIL Open Font License, see `src/Ahnenbaum.Web/wwwroot/fonts`), and the colorful "Rainbow".

### Desktop version

In the folder `electron`, `npm ci` and then `npm run package -- win-x64` or `npm run package -- osx-arm64` (or `/deploy-electron-win-x64` or `/deploy-electron-osx-arm64`, or `/deploy` for all that this computer can make, in Claude Code)
create a package in `artifacts/electron` that runs without .NET installed. This needs Node.js; the macOS package can only be made on macOS.

- Windows (x64): unpack the zip and double-click `Ahnenbaum.exe` in it.
- macOS (Apple Silicon): unpack the `.tar.gz`, move `Ahnenbaum.app` to Applications, run `xattr -dr com.apple.quarantine /Applications/Ahnenbaum.app` once, then double-click it.

It opens in a window of its own (Electron); closing the window ends it.
The button "Help" in the title bar opens a [step-by-step guide for beginners](docs/Guide.pdf) in the language of the UI.

## Features

- People with several first names, last and birth names, dates (also vague ones like "about 1850"), places, notes and photos (chosen, or dragged from a folder into the form; the date of each can be entered, if the file says none or a wrong one). Couples have photos too, e.g. of their wedding.
- A level of certainty for each first name and every other detail: sure, spelling doubts or doubts.
- Parents, spouses (with marriage and divorce) and children.
- The list of people can be searched by name or place; buttons offer the five most frequent last names and places and show only men or only women.
- The start page lists details that do not fit together, e.g. a child born before its mother.
- An assistant above the list of people asks for missing places one by one.
- The person page lists all ancestors, numbered by the Ahnentafel system.
- The family view draws everyone connected as a tree. It can hide in-laws, show only the ancestors (of both sides or one, with their other spouses if wanted), only the children and grandchildren, or both, label relationships ("Uncle · 3"),
  draw the tree normally (a row for each generation), compactly or ultracompactly (the default), mark wedding jubilees, name the longest marriage and the longest lives of the men and women, mark who outlived their spouse by ten years ("Ten Golden Years"), zoom, move the tree by dragging it with the mouse, and print.
- A map shows where everyone was born, married and died.
- Groups give people nicknames, e.g. the grandchildren call Hans "Opa".
- Undo and redo of saved changes (Ctrl/⌘ + Z).

## Data

Everything is stored locally, in the folder `Ahnenbaum` in your home folder:

- `ahnenbaum.abdb`: the SQLite database.
- `ahnenbaum.abdb.md`: a description of the database format, for reading the data with other programs or an AI assistant. It is in the backups too.
- `images/`: the photos, as JPEG files.
- `ahnenbaum.before-….abdb`: safety copies made before updates, imports and restores.

Use another database with `-- --Database:Path=/path/to/file.abdb`; its photos then go into an `images` folder next to it.

Only the map uses the internet: while it is open, OpenStreetMap receives the names of the places (each one once) and the part of the map you look at, but nothing about people.

## Backup

**Database backup** in the "Import / Export" menu saves the database and its photos as one zip file: with **Folder …** in a folder you choose,
with **OneDrive** as `ahnenbaum.zip` in your OneDrive folder, replacing the last one (it is downloaded if there is no such folder).
**Restore database** brings a backup back from either place, after keeping the current data as a safety copy.
If the folder `Ahnenbaum` is missing or empty when the app starts, it asks whether to restore a backup or to create a new database.

## Export and import

Like the backup, both exports go to a folder you choose or to OneDrive (as `ahnenbaum.ged` and `ahnenbaum.json`).
Choosing the folder needs Chrome or Edge; other browsers download the file as usual.

- **Export GEDCOM** saves everyone as a GEDCOM 5.5.1 file (`.ged`), which most genealogy programs can import.
- **Export JSON** saves all data, photos included, as one file; **Import JSON** reads such a file from a folder or OneDrive and replaces all data.

The exported files contain all recorded data, including that of living people, so be careful when sharing them.
