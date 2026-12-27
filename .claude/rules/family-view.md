---
paths:
  - "src/Ahnenbaum.Web/Components/Pages/Family.razor"
  - "src/Ahnenbaum.Web/Components/Pages/PersonDetails.razor"
  - "src/Ahnenbaum.Web/Components/PersonHoverText.cs"
  - "src/Ahnenbaum.Web/Components/ZoomControls.razor"
  - "src/Ahnenbaum.Web/Services/Family*.cs"
  - "src/Ahnenbaum.Web/Services/Kinship.cs"
  - "src/Ahnenbaum.Web/Services/Pedigree.cs"
  - "src/Ahnenbaum.Web/Services/WeddingJubilee.cs"
  - "src/Ahnenbaum.Web/wwwroot/app.css"
  - "src/Ahnenbaum.Web/wwwroot/family-options.js"
  - "src/Ahnenbaum.Web/wwwroot/hover-text.js"
  - "src/Ahnenbaum.Web/wwwroot/print.js"
  - "src/Ahnenbaum.Web/wwwroot/tree-clicks.js"
  - "src/Ahnenbaum.Web/wwwroot/zoom.js"
  - "tests/Ahnenbaum.Tests/Family*"
  - "tests/Ahnenbaum.Tests/KinshipTests.cs"
  - "tests/Ahnenbaum.Tests/PedigreeTests.cs"
  - "tests/Ahnenbaum.Tests/PersonHoverTextTests.cs"
  - "tests/Ahnenbaum.Tests/WeddingJubileeTests.cs"
---

# Family view, ancestors and wedding jubilees

- Family view `/family/{id}` (`/family` = first person entered, linked in the title bar): everyone connected via parents, children and marriages,
  laid out by generation in `Services/FamilyGraph.cs` (barycenter ordering, couples side by side).
  All cards share one width, wide enough for the longest bold name with its nickname (170 to 320 px, estimated from the letters by `FamilyGraph.CardWidthFor`).
  When the layout changes, the cards (keyed by person) move and change their width with a CSS transition; lines and rings are drawn anew and fade in afterwards.
  The "In-laws" checkbox hides the families of people who married in, but not these spouses themselves (`FamilyGraph.WithoutInLaws`), and fits the tree again.
  "Ancestors only" shows just the person with their parents, grandparents and so on (`FamilyGraph.OnlyAncestors`); "In-laws" is disabled meanwhile.
  "Relationship" labels each card with the relationship to the selected person and its degree, e.g. "Uncle · 3" (`Services/Kinship.cs`; the names are resource keys).
  These choices (`Services/FamilyViewOptions.cs`, scoped to the circuit) are also kept in a session cookie, so that they survive a reload such as a change of language.
  "Print" (`wwwroot/print.js`) prints it landscape, scaled to the page width (`--print-scale`), without navigation (`@media print` in app.css).
  Each marriage line carries two golden rings (`GraphRing`, with a gradient as shine; grey and struck through after a divorce) with the marriage as tooltip.
- The family view zooms (`Components/ZoomControls.razor`, `wwwroot/zoom.js`: buttons, Fit, Ctrl/⌘ + wheel, pinch); the level is a CSS variable on `<html>`
  (`--zoom-family`), so re-rendering never resets it. The tree is fitted into the window whenever it opens, so no level is kept. Printing ignores the zoom.
- In the family view hovering over a person shows birth, death, marriages and the start of the notes (`Components/PersonHoverText.cs`).
  These texts, those of the rings and of the pictures are in `data-hover`, shown large by `wwwroot/hover-text.js`: the size of a `title` tooltip cannot be changed.
- In the family view a click flips a card: its back shows birth and death with their places, and the buttons "Family" (centres the family on that person;
  missing for the one already there), ✎ (edit) and ↩: symbols, as "Bearbeiten" would not fit into the narrowest card. A double click opens the edit form: the card boxes carry `data-edit-url`.
  Both are handled by `wwwroot/tree-clicks.js`, which delays the single click briefly to tell the two apart and keeps the state in `data-flipped`,
  unknown to Blazor. "Family" turns all cards to the front again; printing always shows the front. The front is a link only for opening the family in a new tab.
- Wedding jubilees (`Services/WeddingJubilee.cs`: 25, 30, 40, 50, 60, 65, 70, 75 years): the highest one reached before the first death, a divorce
  or today, as a colored badge ("50", or "50+" if the marriage lasted longer) at the rings and on the person page, and in the marriage texts. Vague dates count only as far as certain
  (`GenealogyDate.Range`); with an unknown end (undated divorce, or a spouse who must be dead without a date) none is shown.
- The person page lists the ancestors as a table; the only tree is the family view.
- Ancestors are numbered by the Ahnentafel (Kekulé) system (`Services/Pedigree.cs`).
