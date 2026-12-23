# Ahnenbaum
Shows all ancestors of a person.

## Run

```bash
dotnet run --project src/Ahnenbaum.Web --launch-profile http
```

Then open http://localhost:5096. People are added in the web UI and stored locally in SQLite (`~/ahnenbaum/ahnenbaum.abdb`).

## Export

**Export GEDCOM** in the "Import / Export" menu downloads everyone as a GEDCOM 5.5.1 file (`.ged`), which most genealogy programs can import.
The file contains all recorded data, including that of living people, so be careful when sharing it.
