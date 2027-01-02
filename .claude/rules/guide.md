---
paths:
  - "docs/*.pdf"
  - "scripts/anleitung/**"
---

# Guide for users (PDF)

- The guide (`docs/Guide.pdf` in English, `Anleitung.pdf` in German, `Vejledning.pdf` in Danish) explains the desktop version to older people who rarely use a computer: a tutorial with a made-up family, pages to look things up, and a cheat sheet.
  Never edit a PDF itself: it is printed from `guide.html`, `anleitung.html` or `vejledning.html` in `scripts/anleitung`. Change all three together: they say the same, page by page.
- The build copies them next to the program, also into the desktop packages. The button "Help" in the title bar (`MainLayout.razor`) opens the one in the language of the UI (`Localization.Guides`): `/Guide.pdf` (`Endpoints.MapGuide`) in a tab of its own, in the desktop version the file itself.
- `scripts/anleitung` is ignored by git, so it exists only on the computer where the guide was made. If it is missing, ask the user before writing it anew.
- Make them again from the repository root, after `dotnet build` (needs Chrome), for each language (`de`, `en`, `da`):
  `dotnet run --project scripts/anleitung -- bilder "$PWD" de` takes the pictures (`bilder/*.png`, the others in `bilder/en` and `bilder/da`), `dotnet run --project scripts/anleitung -- pdf "$PWD" de` prints the PDF.
  The second one lists the free space on each page: no page may be "too long", and no picture "missing".
- The pictures come from apps of their own with temporary databases, the tutorial family typed in by the program and the family of the READMEs. Never use the real database.
  The cover and the map are `tree-<language>.png` and `map-<language>.png` from `docs/pictures`.
- Language: "Sie" in German, "du" in Danish, short sentences, no technical words without an explanation, one action per step. Large text (14.5 pt), and pictures as wide as the page allows.
  Name buttons and messages exactly as in the app (`SharedResource.*.resx`). The English guide writes months as words, as 03/12/1850 is refused.
- The red numbers in a picture are those of the steps below it, in the same order (`Shot` in `Program.cs`); they must not cover the words they belong to.
- Each page is a `<section class="page">`; the table of contents (`data-toc`, `data-part`) and references to other pages (`data-ref`) get their numbers by themselves.
- When a change of the app makes a step, a button or a picture of the guide wrong, say so and offer to make it again; do not do it after every change.
  Look at all pages before handing it over.
