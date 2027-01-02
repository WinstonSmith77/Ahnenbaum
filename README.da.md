[English](README.md) | [Deutsch](README.de.md) | Dansk

# Ahnenbaum
Viser alle en persons aner.

![Stamtræet for en opdigtet familie med fotos, vielsesringe og slægtskab](docs/pictures/tree-da.png)

| Personside med alle aner | Stilen “Gotisk” |
| --- | --- |
| ![En persons side med datoer, foto og aneliste](docs/pictures/person-da.png) | ![Det samme stamtræ i stil med en gammel tysk bog](docs/pictures/gothic-da.png) |

Kortet med stederne for fødsler, vielser og dødsfald:

![Et kort med de opdigtede steder og listen over, hvad der skete et af stederne](docs/pictures/map-da.png)

Personerne på billederne og deres steder er opdigtede. Kort: © [OpenStreetMaps bidragydere](https://www.openstreetmap.org/copyright).

## Start

```bash
dotnet run --project src/Ahnenbaum.Web --launch-profile http
```

Åbn derefter http://localhost:5096. Brugerfladen er på engelsk, tysk eller dansk (vælges i titellinjen).
Menuen “Stil” ved siden af skifter til to andre stilarter: “Gotisk”, der ligner en gammel tysk bog
(skrifttype: UnifrakturMaguntia, SIL Open Font License, se `src/Ahnenbaum.Web/wwwroot/fonts`), og den farverige “Regnbue”.

### Desktopversion

I mappen `electron` laver `npm ci` og derefter `npm run package -- win-x64` eller `npm run package -- osx-arm64` (eller `/deploy-electron-win-x64` eller `/deploy-electron-osx-arm64`, eller `/deploy` for alle dem, som denne computer kan lave, i Claude Code)
en pakke i `artifacts/electron`, der kører, uden at .NET er installeret. Det kræver Node.js; macOS-pakken kan kun laves på macOS.

- Windows (x64): pak zip-filen ud, og dobbeltklik på `Ahnenbaum.exe` i den.
- macOS (Apple Silicon): pak `.tar.gz`-filen ud, flyt `Ahnenbaum.app` til Programmer, kør `xattr -dr com.apple.quarantine /Applications/Ahnenbaum.app` én gang, og dobbeltklik derefter på den.

Den åbner i sit eget vindue (Electron); når vinduet lukkes, afsluttes den.
Knappen “Hjælp” i titellinjen åbner en [trin for trin-vejledning for begyndere](docs/Vejledning.pdf) på brugerfladens sprog.

## Funktioner

- Personer med flere fornavne, efternavn og fødenavn, datoer (også omtrentlige som “omkring 1850”), steder, noter og fotos (valgt eller trukket fra en mappe ind i formularen; datoen for hvert foto kan indtastes, hvis filen ikke oplyser nogen eller en forkert). Par har også fotos, f.eks. fra deres bryllup.
- Et niveau af sikkerhed for hvert fornavn og alle andre oplysninger: sikker, stavemåde usikker eller tvivlsom.
- Forældre, ægtefæller (med vielse og skilsmisse) og børn.
- Listen over personer kan søges efter navn eller sted; knapper tilbyder de fem hyppigste efternavne og steder og viser kun mænd eller kun kvinder.
- Startsiden viser oplysninger, der ikke passer sammen, f.eks. et barn, der er født før sin mor.
- En assistent over personlisten spørger om manglende steder ét ad gangen.
- Personsiden viser alle aner i en liste, nummereret efter Kekulés system.
- Familievisningen tegner alle, der er forbundet med personen, som et træ. Den kan skjule svigerfamilier, vise kun forfædrene (på begge sider eller den ene, om ønsket med deres andre ægtefæller), kun børn og børnebørn eller begge dele,
  angive slægtskab (“Onkel · 3”), tegne træet normalt (en række for hver generation), kompakt eller ultrakompakt (standard), markere bryllupsjubilæer, nævne det længste ægteskab og det længste liv blandt mænd og kvinder, markere, hvem der har overlevet sin ægtefælle med ti år (“Ti gyldne år”), zoome, flytte træet med musen og udskrive.
- Et kort viser, hvor alle er født, gift og døde.
- Grupper giver personer kælenavne, f.eks. kalder børnebørnene Hans “Bedste”.
- Gemte ændringer kan fortrydes og gentages (Ctrl/⌘ + Z).

## Data

Alt gemmes lokalt i mappen `Ahnenbaum` i din hjemmemappe:

- `ahnenbaum.abdb`: SQLite-databasen.
- `ahnenbaum.abdb.md`: en beskrivelse af databaseformatet (på engelsk), så dataene kan læses med andre programmer eller en AI-assistent. Den er også med i sikkerhedskopierne.
- `images/`: fotoene som JPEG-filer.
- `ahnenbaum.before-….abdb`: sikkerhedskopier, der laves før opdateringer, importer og gendannelser.

Brug en anden database med `-- --Database:Path=/sti/til/fil.abdb`; dens fotos lægges så i en mappe `images` ved siden af.

Kun kortet bruger internettet: Mens det er åbent, får OpenStreetMap navnene på stederne (hvert navn én gang) og det kortudsnit, du ser på, men intet om personer.

## Sikkerhedskopi

**Sikkerhedskopi af databasen** i menuen “Import / eksport” gemmer databasen og dens fotos som én zip-fil: med **Mappe …** i en mappe, du vælger,
med **OneDrive** som `ahnenbaum.zip` i din OneDrive-mappe, hvor den seneste bliver erstattet (findes der ingen sådan mappe, downloades den).
**Gendan database** henter en sikkerhedskopi tilbage fra et af de to steder, efter at de nuværende data er bevaret som sikkerhedskopi.
Hvis mappen `Ahnenbaum` mangler eller er tom, når appen starter, spørger den, om en sikkerhedskopi skal gendannes, eller om der skal oprettes en ny database.

## Eksport og import

Ligesom sikkerhedskopien gemmes begge eksporter i en mappe, du vælger, eller i OneDrive (som `ahnenbaum.ged` og `ahnenbaum.json`).
Valg af mappe kræver Chrome eller Edge; andre browsere downloader filen som sædvanligt.

- **Eksportér GEDCOM** gemmer alle personer som en GEDCOM 5.5.1-fil (`.ged`), som de fleste slægtsforskningsprogrammer kan importere.
- **Eksportér JSON** gemmer alle data, inklusive fotos, som én fil; **Importér JSON** læser en sådan fil fra en mappe eller OneDrive og erstatter alle data.

De eksporterede filer indeholder alle registrerede data, også om nulevende personer, så vær forsigtig, når du deler dem.
