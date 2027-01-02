---
paths:
  - "src/Ahnenbaum.Web/Components/FamilyMap.razor"
  - "src/Ahnenbaum.Web/Components/Pages/Family.razor*"
  - "src/Ahnenbaum.Web/Components/Pages/PersonDetails.razor"
  - "src/Ahnenbaum.Web/Components/PersonHoverText.cs"
  - "src/Ahnenbaum.Web/Components/PersonText.cs"
  - "src/Ahnenbaum.Web/Components/ZoomControls.razor"
  - "src/Ahnenbaum.Web/Services/MapPlaces.cs"
  - "src/Ahnenbaum.Web/Services/Family*.cs"
  - "src/Ahnenbaum.Web/Services/Kinship.cs"
  - "src/Ahnenbaum.Web/Services/Pedigree.cs"
  - "src/Ahnenbaum.Web/Services/PlaceFinder.cs"
  - "src/Ahnenbaum.Web/Services/WeddingJubilee.cs"
  - "src/Ahnenbaum.Web/wwwroot/app.css"
  - "src/Ahnenbaum.Web/wwwroot/family-map.js"
  - "src/Ahnenbaum.Web/wwwroot/family-options.js"
  - "src/Ahnenbaum.Web/wwwroot/hover-text.js"
  - "src/Ahnenbaum.Web/wwwroot/pan.js"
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

- Family view `/family/{id}` (`/family`, linked in the title bar = nobody selected, with the tree of the largest group of connected people, `FamilyGraph.LargestFamily`): everyone connected via parents, children and marriages,
  laid out by generation in `Services/FamilyGraph.cs` (barycenter ordering, couples side by side), with parts for who is shown (`.Members.cs`), the order of the cards (`.Rows.cs`), the lines (`.Lines.cs`) the compact tree (`.Compact.cs`) and the heights in the ultracompact one (`.Heights.cs`).
  It tries several starting orders, always the same ones, and takes the one with the shortest lines and the least width; in the end each family settles between its parents and its children,
  so that no needless gaps make the tree wide (`FamilyGraphTests.Large_families_stay_close_together`).
  The order does not depend on who is selected (`FamilyGraph.OrderOfEveryone`, found from the person entered first): selecting another one moves nobody in the whole tree,
  and siblings keep their sides also in the compact tree and while in-laws are hidden (`SiblingOrder`).
  All cards share one width, wide enough for the longest bold name with its nickname and the smaller lines (170 to 352 px, estimated from the letters by `FamilyGraph.CardWidthFor`).
  No text on them is smaller than 12 px. Birth and death have a line each: taller cards cost less than wider ones, as "Fit" makes a wide tree smaller.
  When the layout changes, the cards (keyed by person) move and change their width with a CSS transition; lines and rings are drawn anew and fade in afterwards.
  The lines to the children stay in the gap between the rows, so that they cross no card, and have straight vertical ends. The slider "Line Sharpness" (shows the opposite of `FamilyViewOptions.Roundness`, 0 to 200)
  turns them from right angles into S-shaped curves (100, the default) and further into softer ones, but never moves the cards (`FamilyGraph.Bend`; `Curve` for people who are not right below each other). Round lines are cubic B-splines (`FamilyGraph.Half`): neither their direction nor their curvature may jump at a joint (checked by `FamilyGraphTests`).
  The "In-laws" checkbox hides the families of people who married in, but not these spouses themselves (`FamilyGraph.WithoutInLaws`), and fits the tree again.
  A dropdown (`FamilyPart`) chooses "Whole family", "Ancestors only" (the person with their parents, grandparents and so on, `FamilyGraph.OnlyAncestors`),
  "Offspring only" (with their children, grandchildren and so on, without the spouses, `FamilyGraph.OnlyChildren`)
  or "Ancestors and offspring" (both, without siblings and other spouses, `FamilyGraph.OnlyAncestorsAndChildren`); "In-laws" is only enabled for the whole family.
  A second dropdown (`AncestorSide`) beside it, only there with these two parts with ancestors, limits them to "Maternal only" (the mother with all her ancestors), "Paternal only" or "Both sides"; choosing another part sets it back to both.
  The checkbox "Other spouses" beside it, only there with "Ancestors only" (`FamilyViewOptions.ShowOtherSpouses`, off at first) also shows whom these ancestors married besides the other parent, without those spouses' families
  (never another ancestor, so that with one side the other parent stays left out); the text above the tree counts them apart.
  "Relationship" labels each card with the relationship to the selected person and its degree, e.g. "Uncle · 3" (`Services/Kinship.cs`; the names are resource keys).
  Grandparents are keys like "Mother's father", for Danish only (farfar, farmor, morfar, mormor); English and German say grandfather and grandmother. The list of ancestors does the same (`Pedigree.Relationship`).
  These choices (`Services/FamilyViewOptions.cs`, scoped to the circuit) are also kept in a session cookie, so that they survive a reload such as a change of language.
  A dropdown in the menu "Look" (`FamilyViewOptions.Layout`, `TreeLayout`) chooses "Normal" (a row for each generation), "Compact" or "Ultracompact" (the default; the cookie only notes the others). "Compact" gives up the rows of the generations (`FamilyGraph.Compact.cs`): crowded generations are spread over several rows and partners move to where there is room,
  but children stay below their parents. Of many such trees it takes the one shown largest in a usual window, the usual one if none is better. A line that passes a row has a place of its own there (a trunk, with a negative id among the cards of the row), so that it crosses no card. A trunk lies between where its line comes from and where it goes, unless a neighbour in the row is in the way (`Straighten`).
  "Ultracompact" (`ultracompact` in `FamilyGraph.Build`) also gives up the rows of the cards (`FamilyGraph.HeightsOf`): each couple or single card moves up until it meets another card or line, and the oldest of a family down to their children.
  What is above something else in the rows stays above it where they overlap from left to right, and the lines bend only in a room of their own above the children, so that they still cross no card. Spouses of different generations side by side can have different heights there; the line between them is a curve then. It also tries trees squeezed to the width of the fullest row.
  "Line Width" (`FamilyViewOptions.LineWidth`, the CSS variable `--line-width`) sets the width of all lines. Options that only change the look, like these sliders, belong into the menu "Look" (`.look-menu`).
  "Print" (`wwwroot/print.js`) prints it landscape, scaled to the page width (`--print-scale`), without navigation (`@media print` in app.css).
  Each marriage line carries two golden rings (`GraphRing`, with a gradient as shine; grey and struck through after a divorce) with the marriage as tooltip.
  Parents without a recorded marriage are joined by a plain line in the color of the child lines, without rings, so that the line to their children does not start in an empty gap.
- A click on a card selects the person, a click on the selected one selects nobody (its link is `/family`). The selected card (`.graph-card.root`) is tinted, with a thick frame and a glow. Without a selected person the choices that depend on one (part, side, "In-laws", "Relationship")
  are hidden (their row keeps its space) and do not apply, but `FamilyViewOptions` keeps them for the next person (`Family.Part`, `HideInLaws`, `ShowRelations` are what applies).
- The page `/map` ("Map" in the title bar, next to "Family tree"; `Pages/Map.razor`) shows the places of the births, marriages and deaths of everyone on a map, whoever is selected in the tree and whatever its filters hide. Its button "Tree" returns to the tree as it was (`LastView.TreeAmong`; with nobody selected if that person is gone, or after an import or restore; a session cookie keeps the person, so that this also works after loading the map again). The map itself is `Components/FamilyMap.razor`, drawn by `wwwroot/family-map.js`
  with Leaflet, whose files are in `wwwroot/leaflet`: a marker with their number per place, listed after a click (a name there opens the page of the person; `Services/MapPlaces.cs`). Nothing connects the places: the user wants no lines or arrows between them.
  The checkboxes "Births", "Marriages" and "Deaths" choose the places (`FamilyViewOptions.MapKinds`). Only places shown are looked up.
  This is the only part of the app that uses the internet, and only while the map is open. The pictures of the map come from OpenStreetMap (`Map:TileUrl`), and `Services/PlaceFinder.cs` looks up each place once
  at its search service Nominatim (`Map:SearchUrl`; at most one request per second, as its rules demand). Never send anything but the name of the place there, and keep the link to OpenStreetMap on the map.
  Positions are kept by name in the table `PlacePositions`, without coordinates if the place was not found; "Move" or "Set position" below the map and a click on it correct them (can be undone).
  They are in the database backup, but not in the JSON export, and an import leaves them alone. The browser tests use `FakeMapService` instead of OpenStreetMap. It also has the made-up places and the stored parts of the map (`Pictures/map`) for the pictures of the READMEs, which name the missing parts if the view changes.
- Above the tree are two rows (`.tree-title`, `.tree-tools`): the title with who is shown, and the text about the tree on one line with zoom, look and print. In narrow windows the controls get lines of their own.
- The family view zooms (`Components/ZoomControls.razor`, `wwwroot/zoom.js`: buttons, Fit, Ctrl/⌘ + wheel, pinch); the level is a CSS variable on `<html>`
  (`--zoom-family`), so re-rendering never resets it. The tree is fitted into the window whenever it opens, so no level is kept. Printing ignores the zoom.
- While the tree is larger than its window it can be dragged with the mouse, also from a card (`wwwroot/pan.js`, which scrolls `.graph-scroll`); from 5 px on it is a drag, and the click after it is swallowed before `tree-clicks.js` sees it.
- In the family view hovering over a person shows the relationship to the selected one (also while "Relationship" is off), birth, death, the age now or at death (`Services/PersonAge.cs`: "approximately" if the dates leave it open, missing if they say too little), marriages and the start of the notes (`Components/PersonHoverText.cs`).
  These texts, those of the rings and of the pictures are in `data-hover`, shown large by `wwwroot/hover-text.js`: the size of a `title` tooltip cannot be changed.
- In the family view a double click on a person opens their edit form: cards carry `data-edit-url`,
  handled by `wwwroot/tree-clicks.js`, which delays the single click briefly to tell the two apart. A double click on the rings opens the form of the marriage in the same way.
- Wedding jubilees (`Services/WeddingJubilee.cs`: 25, 30, 40, 50, 60, 65, 70, 75 years): the highest one reached before the first death, a divorce
  or today, as a colored badge ("50", or "50+" if the marriage lasted longer) at the rings and on the person page, and in the marriage texts. Vague dates count only as far as certain
  (`GenealogyDate.Range`); with an unknown end (undated divorce, or without a divorce a spouse who must be dead without a date) none is shown.
- A line below the tree (`Family.Statistics`, `.statistics`) names the longest marriage of anyone shown, also if the view leaves out their spouse, in full years as far as certain (`WeddingJubilee.YearsMarried`, the same rules as for the jubilees); it is missing if that is known of none. The hover text of the rings tells the same number for their couple.
  Next to it are the longest life spans of the women and of the men shown, each on its own (nobody whose sex is not known), with the age of the living and a † after the names of the dead (`Family.LongestLife`, `PersonAge`).
- "Ten Golden Years" in the menu "Look" (`FamilyViewOptions.ShowGoldenYears`, off at first) puts a glass on the card of everyone who certainly outlived a spouse, not a divorced one, by ten years (`Services/GoldenYears.cs`):
  a beer for men, an Aperol Spritz for women (`wwwroot/golden-years`), none if the sex is not known, or the date of death of any spouse who is not divorced.
- The person page lists the ancestors as a table; the only tree is the family view.
- Ancestors are numbered by the Ahnentafel (Kekulé) system (`Services/Pedigree.cs`).
