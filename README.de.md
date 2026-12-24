[English](README.md) | Deutsch

# Ahnenbaum
Zeigt alle Vorfahren einer Person.

## Starten

```bash
dotnet run --project src/Ahnenbaum.Web --launch-profile http
```

Dann http://localhost:5096 öffnen. Die Oberfläche ist auf Englisch oder Deutsch (Auswahl in der Titelleiste).

## Funktionen

- Personen mit mehreren Vornamen, Nach- und Geburtsnamen, Daten (auch ungefähre wie „um 1850“), Orten, Notizen und einem Foto.
- Eltern, Ehepartner (mit Heirat und Scheidung) und Kinder.
- Die Personenseite listet alle Vorfahren auf, nummeriert nach der Ahnentafel (Kekulé).
- Die Familienansicht zeigt alle Verwandten als Baum. Sie kann Schwiegerfamilien ausblenden, nur die Vorfahren zeigen,
  Verwandtschaftsbeziehungen beschriften („Onkel · 3“), Hochzeitsjubiläen markieren, zoomen und drucken.
- Gruppen geben Personen Spitznamen, z. B. nennen die Enkel Hans „Opa“.
- Gespeicherte Änderungen lassen sich rückgängig machen und wiederholen (Strg/⌘ + Z).

## Daten

Alles wird lokal gespeichert, im Ordner `ahnenbaum` in deinem Benutzerordner:

- `ahnenbaum.abdb`: die SQLite-Datenbank.
- `images/`: die Fotos, ein JPEG pro Person.
- `ahnenbaum.before-….abdb`: Sicherheitskopien vor Updates, Importen und Wiederherstellungen.

Eine andere Datenbank nutzt man mit `-- --Database:Path=/pfad/zur/datei.abdb`; ihre Fotos kommen dann in einen Ordner `images` daneben.

## Sicherung

**Datenbank sichern** im Menü „Import / Export“ schreibt die Datenbank mit ihren Fotos als `ahnenbaum.zip` in deinen OneDrive-Ordner
(oder lädt sie herunter, wenn es keinen gibt). **Aus OneDrive wiederherstellen** holt diese Sicherung zurück, nachdem die aktuellen Daten als Sicherheitskopie behalten wurden.

## Export und Import

- **GEDCOM exportieren** lädt alle Personen als GEDCOM-5.5.1-Datei (`.ged`) herunter, die die meisten Genealogieprogramme importieren können.
- **JSON exportieren** lädt alle Daten samt Fotos als eine Datei herunter; **JSON importieren** liest so eine Datei und ersetzt alle Daten.

Die exportierten Dateien enthalten alle erfassten Daten, auch die von lebenden Personen. Gib sie also nur mit Bedacht weiter.
