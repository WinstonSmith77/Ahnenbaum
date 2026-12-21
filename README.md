# Ahnenbaum
Shows all ancestors of a person.

## Run

```bash
dotnet run --project src/Ahnenbaum.Web --launch-profile http
```

Then open http://localhost:5096. People are added in the web UI and stored locally in SQLite (`src/Ahnenbaum.Web/App_Data/ahnenbaum.db`).

## Export

**Export GEDCOM** on the People page downloads everyone as a GEDCOM 5.5.1 file (`.ged`), which most genealogy programs can import.
The file contains all recorded data, including that of living people, so be careful when sharing it.
