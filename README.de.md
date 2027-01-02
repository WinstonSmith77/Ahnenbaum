[English](README.md) | Deutsch | [Dansk](README.da.md)

# Ahnenbaum
Zeigt alle Vorfahren einer Person.

![Der Stammbaum einer erfundenen Familie mit Fotos, Eheringen und Verwandtschaftsbeziehungen](docs/pictures/tree-de.png)

| Personenseite mit allen Vorfahren | Der Stil „Altdeutsch“ |
| --- | --- |
| ![Die Seite einer Person mit ihren Daten, ihrem Foto und der Liste der Vorfahren](docs/pictures/person-de.png) | ![Derselbe Stammbaum im Stil eines alten deutschen Buches](docs/pictures/gothic-de.png) |

Die Karte mit den Orten von Geburten, Hochzeiten und Todesfällen:

![Eine Karte mit den erfundenen Orten und der Liste der Ereignisse an einem davon](docs/pictures/map-de.png)

Die Personen auf den Bildern und ihre Orte sind erfunden. Karte: © [OpenStreetMap-Mitwirkende](https://www.openstreetmap.org/copyright).

## Starten

```bash
dotnet run --project src/Ahnenbaum.Web --launch-profile http
```

Dann http://localhost:5096 öffnen. Die Oberfläche ist auf Englisch, Deutsch oder Dänisch (Auswahl in der Titelleiste).
Das Menü „Stil“ daneben wechselt zu zwei weiteren Stilen: „Altdeutsch“, der wie ein altes deutsches Buch aussieht
(Schrift: UnifrakturMaguntia, SIL Open Font License, siehe `src/Ahnenbaum.Web/wwwroot/fonts`), und dem bunten „Regenbogen“.

### Desktop-Version

Im Ordner `electron` erzeugen `npm ci` und dann `npm run package -- win-x64` oder `npm run package -- osx-arm64` (bzw. `/deploy-electron-win-x64` oder `/deploy-electron-osx-arm64`, oder `/deploy` für alle, die dieser Computer erzeugen kann, in Claude Code)
in `artifacts/electron` ein Paket, das ohne installiertes .NET läuft. Dafür ist Node.js nötig; das macOS-Paket lässt sich nur unter macOS erzeugen.

- Windows (x64): die Zip-Datei entpacken und darin `Ahnenbaum.exe` doppelklicken.
- macOS (Apple Silicon): die `.tar.gz`-Datei entpacken, `Ahnenbaum.app` in die Programme verschieben, einmal `xattr -dr com.apple.quarantine /Applications/Ahnenbaum.app` ausführen, dann doppelklicken.

Sie öffnet sich in einem eigenen Fenster (Electron); das Schließen des Fensters beendet sie.
Der Knopf „Hilfe“ in der Titelleiste öffnet eine [Schritt-für-Schritt-Anleitung für Einsteiger](docs/Anleitung.pdf) in der Sprache der Oberfläche.

## Funktionen

- Personen mit mehreren Vornamen, Nach- und Geburtsnamen, Daten (auch ungefähre wie „um 1850“), Orten, Notizen und Fotos (ausgewählt oder aus einem Ordner in das Formular gezogen; das Datum jedes Fotos lässt sich eintragen, falls die Datei keines oder ein falsches angibt). Auch Paare haben Fotos, z. B. von ihrer Hochzeit.
- Eine Stufe der Sicherheit für jeden Vornamen und jede andere Angabe: sicher, Schreibweise unsicher oder zweifelhaft.
- Eltern, Ehepartner (mit Heirat und Scheidung) und Kinder.
- Die Liste der Personen lässt sich nach Namen oder Orten durchsuchen; Schaltflächen bieten die fünf häufigsten Nachnamen und Orte an und zeigen nur Männer oder nur Frauen.
- Die Startseite nennt Angaben, die nicht zusammenpassen, z. B. ein Kind, das vor seiner Mutter geboren ist.
- Ein Assistent über der Personenliste fragt fehlende Orte nacheinander ab.
- Die Personenseite listet alle Vorfahren auf, nummeriert nach der Ahnentafel (Kekulé).
- Die Familienansicht zeigt alle Verwandten als Baum. Sie kann Schwiegerfamilien ausblenden, nur die Vorfahren (beider Seiten oder einer, auf Wunsch mit ihren weiteren Ehepartnern), nur die Kinder und Enkel oder beides zeigen,
  Verwandtschaftsbeziehungen beschriften („Onkel · 3“), den Baum normal (eine Zeile je Generation), kompakt oder ultrakompakt (Voreinstellung) zeichnen, Hochzeitsjubiläen markieren, die längste Ehe und das längste Leben der Männer und der Frauen nennen, kennzeichnen, wer den Ehepartner um zehn Jahre überlebt hat („Zehn Goldene Jahre“), zoomen, den Baum mit der Maus verschieben und drucken.
- Eine Karte zeigt, wo alle geboren sind, geheiratet haben und gestorben sind.
- Gruppen geben Personen Spitznamen, z. B. nennen die Enkel Hans „Opa“.
- Gespeicherte Änderungen lassen sich rückgängig machen und wiederholen (Strg/⌘ + Z).

## Daten

Alles wird lokal gespeichert, im Ordner `Ahnenbaum` in deinem Benutzerordner:

- `ahnenbaum.abdb`: die SQLite-Datenbank.
- `ahnenbaum.abdb.md`: eine Beschreibung des Datenbankformats (auf Englisch), um die Daten mit anderen Programmen oder einem KI-Assistenten zu lesen. Sie ist auch in den Sicherungen.
- `images/`: die Fotos als JPEG-Dateien.
- `ahnenbaum.before-….abdb`: Sicherheitskopien vor Updates, Importen und Wiederherstellungen.

Eine andere Datenbank nutzt man mit `-- --Database:Path=/pfad/zur/datei.abdb`; ihre Fotos kommen dann in einen Ordner `images` daneben.

Nur die Karte nutzt das Internet: Solange sie offen ist, erhält OpenStreetMap die Namen der Orte (jeden einmal) und den angesehenen Kartenausschnitt, aber nichts über Personen.

## Sicherung

**Datenbank-Sicherung** im Menü „Import / Export“ speichert die Datenbank mit ihren Fotos als eine Zip-Datei: mit **Ordner …** in einem Ordner deiner Wahl,
mit **OneDrive** als `ahnenbaum.zip` in deinem OneDrive-Ordner, wobei die letzte ersetzt wird (gibt es keinen solchen Ordner, wird sie heruntergeladen).
**Datenbank wiederherstellen** holt eine Sicherung von beiden Orten zurück, nachdem die aktuellen Daten als Sicherheitskopie behalten wurden.
Fehlt der Ordner `Ahnenbaum` beim Start der App oder ist er leer, fragt sie, ob eine Sicherung wiederhergestellt oder eine neue Datenbank angelegt werden soll.

## Export und Import

Wie die Sicherung landen beide Exporte in einem Ordner deiner Wahl oder in OneDrive (als `ahnenbaum.ged` und `ahnenbaum.json`).
Den Ordner wählen kann man in Chrome und Edge; andere Browser laden die Datei wie gewohnt herunter.

- **GEDCOM exportieren** speichert alle Personen als GEDCOM-5.5.1-Datei (`.ged`), die die meisten Genealogieprogramme importieren können.
- **JSON exportieren** speichert alle Daten samt Fotos als eine Datei; **JSON importieren** liest so eine Datei aus einem Ordner oder aus OneDrive und ersetzt alle Daten.

Die exportierten Dateien enthalten alle erfassten Daten, auch die von lebenden Personen. Gib sie also nur mit Bedacht weiter.
