---
paths:
  - "src/Ahnenbaum.Web/Data/**"
  - "src/Ahnenbaum.Web/Services/PersonService*.cs"
  - "src/Ahnenbaum.Web/Services/GroupService*.cs"
  - "src/Ahnenbaum.Web/Services/ChangeHistory.cs"
  - "src/Ahnenbaum.Web/Components/**/*.razor"
  - "tests/Ahnenbaum.Tests/**"
---

# Data: people, names, dates, groups, undo

- The schema is managed with EF Core migrations (`src/Ahnenbaum.Web/Data/Migrations`), applied at startup by `Data/DatabaseMigrator.cs`.
  It also adopts databases created by the old `EnsureCreated` (no history table) by marking the migrations their tables already match.
  Before applying new migrations to an existing file it saves a copy next to it, e.g. `ahnenbaum.before-AddLastNames.abdb`
  (an older copy of that name is kept, the new one gets `-2`). It refuses to start with a database that has migrations it does not know, i.e. from a newer version.
- Open the database only with `DatabaseFile.ConnectionString`, never with a path put into a text: a `;` in the name of a folder would break it.
- `Data/DatabaseDescription.md` describes the format for people and AI assistants who read the database without the app. It is embedded in the app, written next to the database at startup
  (`ahnenbaum.abdb.md`, replaced when it differs) and put into every backup. Change it with every migration, and also when only the meaning of stored values changes (e.g. the form of dates, a new enum value, the names of photo files).
  `DatabaseDescriptionTests` compares its tables and columns with the real ones, runs its SQL examples, and fails after a new migration until the version in it is changed too.
- `PersonService` is one class in several files: people and their children (`PersonService.cs`), `.Marriages.cs`, `.Photos.cs`, and `.Names.cs` for last names and places.
- What is stored is cleaned first by `Person.CleanCopy` and `Marriage.CleanCopy` (texts trimmed, null instead of empty ones, no doubts about empty fields): both by the forms and by the import. A new column has to be copied there.
- Data model: `Person` with `FatherId`/`MotherId`.
- Dates are stored as GEDCOM date values ("12 MAR 1850", "ABT 1850", "BET 1850 AND 1860"), see `Data/GenealogyDate.cs`:
  `PersonService` converts typed text on save and refuses unclear dates (an old unclear value may stay unchanged, as it is stored or as the forms show it: "31 FEB 1850" is "31 February 1850" there);
  the UI shows them translated (`GenealogyDate.Format`, words like "about {0}" are resource keys).
  At startup `DatabaseMigrator.NormalizeDates` converts older dates (backup like `ahnenbaum.before-NormalizeDates-2026-12-21-153000.abdb` first); the import converts them itself;
  unclear ones are kept and listed on the start page. A date that means no day ("between 1860 and 1850", "after 9999") counts as unclear.
- Details that do not fit together (`Services/Contradiction.cs`: death before birth, a child older than its mother, a wedding after a death …) are never refused,
  only listed on the start page. Only certain contradictions count: it compares the earliest and latest possible days, with 5 years of leeway for "about" and "estimated".
  `PersonService.SaveAsync` refuses a woman as new father and a man as new mother; an old link of that kind (only an import brings a new one) stays and is listed too.
- First names are a list per person (`Person.FirstNames`, a JSON array in the column), edited one field each in `Components/FirstNamesInput.razor`.
  `Person.FirstName` is all of them in one text (not stored; not usable in database queries).
  One of them is the main one, chosen with the star (`Person.MainFirstName`, null for the first one). The family view shows that one and the last name in bold
  (`Person.ShortName`), below it in small text all first names if there are several and on a line of its own the birth name ("née Doe", only if it differs: `Person.OtherBirthName`), and the complete name in the hover text.
- Levels of certainty (`Data/Certainty.cs`: Sure, Spelling doubts, Doubts): one for each first name (`Person.FirstNameCertainties`, in the order of the names, empty if all are sure)
  and one for each other field (`Person.Certainty`, columns `Certainty_…`), but none for relatives, marriages, nicknames, notes and photos. An empty field is always saved as sure (`CleanCertainty`).
  Names and dates stay without extra signs; `Components/CertaintyText.cs` underlines them (wavy for the spelling, dotted for doubts) on the person page and the cards and says it in words there and in the hover text;
  the signs (green check mark, letter on a wavy line, question mark) are pictures in `wwwroot/certainty`.
- Last names live in the `LastNames` table (unique, case-insensitive; SQLite ignores the case of A to Z only, so the services compare names of people and groups themselves, as the import does); `Person.LastNameId` and `Person.BirthNameId` point to it.
  The person form picks them from a dropdown (`Components/LastNameSelect.razor`) with "+ New last name…" for new ones, right below the empty entry. The most frequent names come first (birth names count too), then by the alphabet.
  Names nobody has any more are deleted with every save or deletion of a person (`PersonService.DeleteUnusedLastNamesAsync`, last, as part of that change, so undo brings them back).
  Queries must `Include` both names (`PersonService.WithNames`), otherwise `FullName` lacks the last name.
- Places are plain text (`Person.BirthPlace`, `Person.DeathPlace`, `Marriage.Place`), without a table of their own. The forms offer all places used so far, the most frequent first, in a dropdown
  (`Components/PlaceSelect.razor`, `PersonService.GetPlacesAsync`) with "+ New place…" for new ones, right below "– none –"; a place no longer used by anyone disappears from it.
  "Ask for missing places" above the list of people (`Components/MissingPlacesAssistant.razor`) asks for them one by one (`Services/MissingPlace.cs`): births, deaths with a date, then marriages.
  Each answer is saved and can be undone on its own; the questions are those of when it was opened, so skipped ones come again only after opening it anew.
  It asks before a place that was chosen or typed but not saved is lost (Skip, Close, Escape, another page), and undo and redo are off meanwhile (`PendingInput` as a service).
- Every stored text has a longest length (constants in `Person`, `LastName`, `PersonGroup` and `Nickname`), checked in three places: `maxlength` of the field, the service that saves it, and `JsonDumpCheck`.
  Notes may have 100,000 characters; `Program.cs` lets the browser send messages that large, as SignalR otherwise ends the connection above 32 KB.
- The list of people is searched by one text (`Services/PeopleSearch.cs`): part of a name, birth name or place, and the word for a sex. The buttons below it (male, female, and the five most frequent last names and places
  with their numbers of people) only change this text and are pressed only while it says exactly that, so that both always agree.
- Spouses: `Marriage` links `Person1Id` and `Person2Id` (with date, place, divorce, and photos, see `photos.md`); it is deleted together with either spouse.
  In the GEDCOM export a marriage joins the `FAM` of the couple's children, or gets a `FAM` of its own.
- Groups (`PersonGroup`, table `Groups`, unique name ignoring case) have members (`GroupMember`) and give people nicknames (`Nickname`, at most one per group and person,
  e.g. the grandchildren call Hans "Opa"); both are deleted with their group or person (`Services/GroupService.cs`, nicknames in `GroupService.Nicknames.cs`). The page `/groups` lists them,
  `/groups/new` and `/groups/{id}/edit` edit name and members; the nicknames are entered in the person form, one field per group (`Components/NicknamesInput.razor`).
  The family view uses the nicknames of the groups the selected person belongs to (`GroupService.GetNicknamesUsedByAsync`, joined by " / " if they differ),
  between main first name and last name on the cards: Sven “Opa” Meyer (`Person.ShortNameWith`).
  Quotation marks follow the UI language („Opa“ in German): put a nickname or typed text into them with `QuotedText.Quote`, never into fixed ones.
  The person form refuses different nicknames from two groups that share a member (`GroupService.FindNicknameConflictAsync`, the same one ignoring case is fine),
  the group form refuses new members who would see two different nicknames that way (`FindMemberConflictAsync`; members already in the group are not checked).
- Undo and redo (`Components/UndoButtons.razor` in the title bar, `wwwroot/undo.js` for Ctrl/⌘ + Z) take back saved changes, one press of Save or Delete at a time.
  `Services/ChangeHistory.cs` (singleton, in memory: gone after a restart, at most 50) compares the tables before and after and writes the changed rows back
  (except new rows of `PlacePositions`: a map open in another tab looks places up while something is saved).
  Every write from a page must run inside `History.RecordAsync` (or `RecordOrRevertAsync`, if it has several steps that can fail); a new table must be added to `ChangeHistory.Tables`. Import and restore run inside `ReplaceAllAsync`, so that nothing is saved meanwhile, and it forgets everything afterwards, as they keep a backup file.
  The buttons are off while a form is open. Afterwards `MainLayout` builds the page anew by its `@key`.
