# The database of Ahnenbaum

This file describes the database file next to it (`.abdb`), for people and for AI assistants who want to read it without the app.
Ahnenbaum, an app for family trees, writes this file itself and replaces it when the format changes, so notes added here get lost.

- The database is an ordinary **SQLite 3** file, whatever its extension: open it with any SQLite tool.
- Work on a **copy** and only read. The app relies on rules the database does not enforce, so change data in the app.
- While the app runs, the latest changes can still be in the file ending in `-wal`. Copy that one too, or use the menu "Import / Export" → "Database backup".
- It holds personal data, also of **living people**. Think about that before giving it to anyone or to an online service.
- Other files named `….before-….abdb` are older safety copies. They can have an older format than the one described here.

Version of the format described here: `20270101092539_AddPhotoDates`.
It fits a database whose newest `MigrationId` in the table `__EFMigrationsHistory` is the same.

## Tables

`Id` is always the primary key. Columns ending in `Id` point to the `Id` of another table. Unknown values are `NULL`.

### People

One row per person.

| Column | Meaning |
| --- | --- |
| `FirstNames` | all first names in their order, as a JSON array: `["Anna","Maria"]` |
| `MainFirstName` | the first name the person goes by; `NULL` means the first one of `FirstNames` |
| `LastNameId` | the last name → `LastNames` |
| `BirthNameId` | the last name at birth, if recorded; usually only if it differs → `LastNames` |
| `Sex` | 0 = unknown, 1 = male, 2 = female |
| `FatherId`, `MotherId` | the parents → `People`; `NULL` if not recorded |
| `BirthDate`, `DeathDate` | dates, see below |
| `BirthPlace`, `DeathPlace` | places as plain text, at most 200 characters |
| `Notes` | free text, at most 100,000 characters |
| `FirstNameCertainties` | a certainty for each of `FirstNames`, as a JSON array of numbers; `[]` means all are sure |
| `Certainty_LastName`, `Certainty_BirthName`, `Certainty_Sex`, `Certainty_BirthDate`, `Certainty_BirthPlace`, `Certainty_DeathDate`, `Certainty_DeathPlace` | the certainty of that column |

Certainty: 0 = sure, 1 = the spelling is doubtful, 2 = the value itself is doubtful.

A person without a date of death is not necessarily alive: the date may just be unknown.
Children, siblings and further relatives are not stored, but follow from `FatherId` and `MotherId`.

### LastNames

`Name`: each last name once, shared by everyone who has it.

### Marriages

One row per couple, married or partners. Parents of a common child do not always have one.

| Column | Meaning |
| --- | --- |
| `Person1Id`, `Person2Id` | the couple → `People`; the order has no meaning, so look for a person in both |
| `Date`, `Place` | the wedding |
| `Divorced` | 0 = no, 1 = yes |
| `DivorceDate` | the date of the divorce, if known |

### Photos, MarriagePhotos

The pictures are not in the database, but JPEG files in the folder `images` next to it.
`Photos` holds those of a person, `MarriagePhotos` those of a couple, such as their wedding or their gravestone.

| Column | Meaning |
| --- | --- |
| `PersonId` | who the photo shows → `People` |
| `MarriageId` | the couple the photo shows → `Marriages` |
| `Position` | the order of the photos of the person or couple; the lowest one is the main photo |
| `UpdatedAt` | when the photo was added to the app (UTC), not when it was taken |
| `FileName` | the name of its file in `images`; `NULL` for one named the old way (see below) |
| `DateTaken` | when it was taken, as entered, a date like the others (see "Dates"); `NULL`: only the file may say it (EXIF) |

The file is named after the person, e.g. `Anna_Doe.jpg`, `Anna_Doe_2.jpg`, that of a couple after both, e.g. `Max_Doe_Anna_Doe.jpg`.
Without a `FileName` it is `<PersonId>-<ticks>.jpg` or `m<MarriageId>-<ticks>.jpg`; the ticks are `UpdatedAt` in units of 100 nanoseconds since 0001-01-01 (see the example below).

### Groups, GroupMembers, Nicknames

Groups of people, such as the grandchildren, and what they call others.

- `Groups`: `Name` is the name of the group.
- `GroupMembers`: `PersonId` belongs to the group `GroupId`.
- `Nicknames`: the members of the group `GroupId` call the person `PersonId` by the nickname `Name`.

### PlacePositions

Where places are on the map: `Name` is the text used as place in `People` and `Marriages`, with its `Latitude` and `Longitude` in degrees.
Both are `NULL` if the place was not found. Places never shown on the map are missing here.

### Other tables

Tables starting with `__EF` or `sqlite_` are technical. `__EFMigrationsHistory` tells the version of the format (see above).

## Dates

Dates are text in the form of GEDCOM 5.5.1, with English month codes (JAN, FEB, MAR, APR, MAY, JUN, JUL, AUG, SEP, OCT, NOV, DEC).
They cannot be sorted or compared as text.

| Example | Meaning |
| --- | --- |
| `12 MAR 1850`, `MAR 1850`, `1850` | a day, a month, a year |
| `ABT 1850` | about 1850 |
| `EST 1850` | estimated 1850 |
| `BEF 1850`, `AFT 1850` | before, after 1850 |
| `BET 1850 AND 1860` | some time between the two |

Old entries may have another text that the app could not read as a date.

## Examples

Everyone with their names and parents:

```sql
SELECT p.Id,
       (SELECT group_concat(value, ' ') FROM json_each(p.FirstNames)) AS FirstNames,
       n.Name AS LastName, b.Name AS BirthName, p.BirthDate, p.DeathDate, p.FatherId, p.MotherId
FROM People p
LEFT JOIN LastNames n ON n.Id = p.LastNameId
LEFT JOIN LastNames b ON b.Id = p.BirthNameId;
```

All ancestors of the person with the id 1, generation 1 being the parents:

```sql
WITH RECURSIVE Ancestors(Id, Generation) AS (
    SELECT 1, 0
    UNION
    SELECT parent.Id, a.Generation + 1
    FROM Ancestors a
    JOIN People child ON child.Id = a.Id
    JOIN People parent ON parent.Id IN (child.FatherId, child.MotherId)
)
SELECT a.Generation, p.* FROM Ancestors a JOIN People p ON p.Id = a.Id WHERE a.Generation > 0 ORDER BY a.Generation;
```

The photo files of all people, the main photo first (for couples use `MarriagePhotos` and `MarriageId`, and `'m' || MarriageId` in the name of one without a `FileName`):

```sql
SELECT PersonId,
       'images/' || COALESCE(FileName, PersonId || '-' || ((CAST(strftime('%s', substr(UpdatedAt, 1, 19)) AS INTEGER) + 62135596800) * 10000000
           + CAST(substr(substr(UpdatedAt, 21) || '0000000', 1, 7) AS INTEGER)) || '.jpg') AS File
FROM Photos
ORDER BY PersonId, Position, Id;
```
