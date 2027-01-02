---
paths:
  - "docs/Anleitung.pdf"
  - "scripts/anleitung/**"
---

# German guide for users (PDF)

- `docs/Anleitung.pdf` explains the desktop version to older people who rarely use a computer: a tutorial with a made-up family, pages to look things up, and a cheat sheet.
  It exists only in German. Never edit the PDF itself: it is printed from `scripts/anleitung/anleitung.html`.
- The build copies it next to the program, also into the desktop packages. The button "Hilfe" in the title bar (`MainLayout.razor`, only while the UI is German) opens it: `/anleitung.pdf` (`Endpoints.MapGuide`) in a tab of its own, in the desktop version the file itself.
- `scripts/anleitung` is ignored by git, so it exists only on the computer where the guide was made. If it is missing, ask the user before writing it anew.
- Make it again from the repository root, after `dotnet build` (needs Chrome):
  `dotnet run --project scripts/anleitung -- bilder "$PWD"` takes the pictures (`bilder/*.png`), `dotnet run --project scripts/anleitung -- pdf "$PWD"` prints the PDF.
  The second one lists the free space on each page: no page may be "too long", and no picture "missing".
- The pictures come from apps of their own with temporary databases, the tutorial family typed in by the program and the family of the READMEs. Never use the real database.
  The cover and the map are `tree-de.png` and `map-de.png` from `docs/pictures`.
- Language: "Sie", short sentences, no technical words without an explanation, one action per step. Large text (14.5 pt), and pictures as wide as the page allows.
  Name buttons and messages exactly as in `SharedResource.de.resx`.
- The red numbers in a picture are those of the steps below it, in the same order (`Shot` in `Program.cs`); they must not cover the words they belong to.
- Each page is a `<section class="page">`; the table of contents (`data-toc`, `data-part`) and references to other pages (`data-ref`) get their numbers by themselves.
- When a change of the app makes a step, a button or a picture of the guide wrong, say so and offer to make it again; do not do it after every change.
  Look at all pages before handing it over.
