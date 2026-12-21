# Ahnenbaum

Anzeige aller Ahnen (siehe README.md).

## Stand

- Blazor Web App (.NET 11, Interactive Server) in `src/Ahnenbaum.Web`, Tests (xUnit) in `tests/Ahnenbaum.Tests`.
- Daten werden in der Oberfläche angelegt und per EF Core in SQLite gespeichert,
  standardmäßig `src/Ahnenbaum.Web/App_Data/ahnenbaum.db` (Einstellung `Datenbank:Pfad`, per `.gitignore` ausgeschlossen).
- Schema wird mit `EnsureCreated` angelegt, es gibt noch keine Migrations. Bei Schemaänderungen auf Migrations umstellen.
- Datenmodell: `Person` mit `VaterId`/`MutterId`; Daten als Freitext (z. B. „um 1850“).
- Ahnen werden nach Kekulé nummeriert (`Services/Ahnentafel.cs`).

## Befehle

- Bauen: `dotnet build`
- Testen: `dotnet test`
- Starten: `dotnet run --project src/Ahnenbaum.Web --launch-profile http` → http://localhost:5096
- Mit eigener DB: `... -- --Datenbank:Pfad=/pfad/zur/test.db`

## Hinweise

- Mit dem Benutzer Deutsch sprechen.
- Echte Familiendaten, besonders von lebenden Personen, nicht committen. Für Tests erfundene Daten verwenden.
