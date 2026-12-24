English | [Deutsch](README.de.md)

# Ahnenbaum
Shows all ancestors of a person.

## Run

```bash
dotnet run --project src/Ahnenbaum.Web --launch-profile http
```

Then open http://localhost:5096. The UI is in English or German (picker in the title bar).

## Features

- People with several first names, last and birth names, dates (also vague ones like "about 1850"), places, notes and a photo.
- Parents, spouses (with marriage and divorce) and children.
- The person page lists all ancestors, numbered by the Ahnentafel system.
- The family view draws everyone connected as a tree. It can hide in-laws, show only the ancestors, label relationships ("Uncle · 3"),
  mark wedding jubilees, zoom and print.
- Groups give people nicknames, e.g. the grandchildren call Hans "Opa".
- Undo and redo of saved changes (Ctrl/⌘ + Z).

## Data

Everything is stored locally, in the folder `ahnenbaum` in your home folder:

- `ahnenbaum.abdb`: the SQLite database.
- `images/`: the photos, one JPEG per person.
- `ahnenbaum.before-….abdb`: safety copies made before updates, imports and restores.

Use another database with `-- --Database:Path=/path/to/file.abdb`; its photos then go into an `images` folder next to it.

## Backup

**Back up database** in the "Import / Export" menu writes the database and its photos as `ahnenbaum.zip` to your OneDrive folder
(or downloads it if there is none). **Restore from OneDrive** brings that backup back, after keeping the current data as a safety copy.

## Export and import

- **Export GEDCOM** downloads everyone as a GEDCOM 5.5.1 file (`.ged`), which most genealogy programs can import.
- **Export JSON** downloads all data, photos included, as one file; **Import JSON** reads such a file and replaces all data.

The exported files contain all recorded data, including that of living people, so be careful when sharing them.
