# Ahnenbaum

Shows all ancestors of a person (see README.md).

## Status

- Blazor Web App (.NET 11, Interactive Server) in `src/Ahnenbaum.Web`, tests (xUnit) in `tests/Ahnenbaum.Tests`.
- UI and code are in English.
- People are added in the UI and stored via EF Core in SQLite,
  by default `src/Ahnenbaum.Web/App_Data/ahnenbaum.db` (setting `Database:Path`, excluded via `.gitignore`).
- The schema is created with `EnsureCreated`; there are no migrations yet. Switch to migrations before changing the schema once real data exists.
- Data model: `Person` with `FatherId`/`MotherId`; dates are free text (e.g. "about 1850").
- Spouses: `Marriage` links `Person1Id` and `Person2Id` (with date, place, divorce); it is deleted together with either spouse.
  In the GEDCOM export a marriage joins the `FAM` of the couple's children, or gets a `FAM` of its own.
- Ancestors are numbered by the Ahnentafel (Kekulé) system (`Services/Pedigree.cs`).
- Family view `/family/{id}` (`/family` = first person entered): everyone connected via parents, children and marriages,
  laid out by generation in `Services/FamilyGraph.cs` (barycenter ordering, couples side by side).
- GEDCOM 5.5.1 export of all people: `GET /export/gedcom` (`Services/GedcomExporter.cs`); free-text dates are converted in `Services/GedcomDate.cs`, unclear ones become date phrases. There is no import yet.

## Commands

- Build: `dotnet build`
- Test: `dotnet test`
- Run: `dotnet run --project src/Ahnenbaum.Web --launch-profile http` → http://localhost:5096
- With a separate DB: `... -- --Database:Path=/path/to/test.db`

## Notes

- Talk to the user in Englisch.
- Never commit real family data, especially of living people. Use made-up data for tests.

