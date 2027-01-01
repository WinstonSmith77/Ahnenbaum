---
paths:
  - "src/Ahnenbaum.Web/**/*Photo*"
  - "src/Ahnenbaum.Web/**/Jpeg*.cs"
  - "src/Ahnenbaum.Web/Data/DatabaseMigrator.cs"
  - "src/Ahnenbaum.Web/Services/BackupService.cs"
  - "src/Ahnenbaum.Web/Components/Pages/PersonDetails.razor"
  - "src/Ahnenbaum.Web/Components/Pages/PersonEdit*"
  - "src/Ahnenbaum.Web/Components/Pages/MarriageEdit.razor"
  - "src/Ahnenbaum.Web/Components/Pages/Family.razor"
  - "src/Ahnenbaum.Web/wwwroot/hover-text.js"
  - "src/Ahnenbaum.Web/wwwroot/photo-drop.js"
  - "tests/Ahnenbaum.Tests/*Photo*"
  - "tests/Ahnenbaum.Tests/Jpeg*"
---

# Photos

- Photos: any number of JPEGs per person, each a file in the folder `images` next to the database, named `Firstname_Lastname.jpg`, `Firstname_Lastname_2.jpg` … (`Data/PhotoNames.cs`, stored in the column `FileName`, property `SavedName`;
  without one the old `<personId>-<UpdatedAt ticks>.jpg`, as in older safety copies). A renamed person's files are copied to the new name at the next start;
  the `Photos` table (`PersonPhoto`: `Id`, `PersonId`, `UpdatedAt`, `Position`; deleted with the person) holds no image. Person and `UpdatedAt` are unique (and name the file of a photo without a `FileName`);
  `PersonService.SetPhotosAsync` gives each new photo its own time. The photo with the lowest `Position` is the main one, shown in the family view.
  Files are never changed: a new photo gets a new file,
  and a removed one stays until the next start, so that undo and the safety copies can point back to it. At startup `PhotoFiles.DeleteUnused` deletes the files
  that neither the database (whatever its extension) nor its safety copies nor any other `.abdb`/`.db` file next to it uses (none if one of them cannot be read).
  File names are always compared with `PhotoNames.Comparer`: Windows and macOS ignore the case, and macOS takes `Strauß` and `Strauss`, or a composed and a decomposed `ü`, for the same file, so that one photo would overwrite the other.
  A name like `Anna_Doe_2.jpg` counts as the app's only if it is that of a person or couple, or of a used file: other files such as `IMG_2296.jpg` are never deleted
  (so the files of a deleted person stay).
  It opens them as `immutable`, as SQLite would otherwise leave a `-shm` and a `-wal` file next to each copy; only one with changes in a `-wal` or `-journal` file is opened as usual.
  People and couples with a photo whose file is missing are listed on the start page (`PhotoFiles.FindMissingAsync`).
  Up to 0.0.84 the photos were blobs in that table: before the migration `MovePhotosToFiles` drops the column, `DatabaseMigrator` writes them out as files;
  up to 0.0.87 a person had at most one photo (key `PersonId`, migration `AllowSeveralPhotos`).
  Edited in the person form (`Components/PhotoInput.razor`, its state in `PhotoChoice`; applied on Save): several files at once (checked by the JPEG signature; above 5 MB with a warning, `PersonService.LargePhotoBytes`; above 20 MB refused, `MaxPhotoBytes`),
  chosen or dropped on the photo box (`wwwroot/photo-drop.js` hands them to the file input; holding them over the Media tab opens it; while files are read the input is disabled, as another choice would lose those not read yet),
  removed with ×, reordered with ← →, the star moves one to the front as main photo. Served by `GET /photos/{photoId}?v=<ticks>` (`PhotoInfo.Url`).
  The tree, its box with the large photos and the miniatures of the person page use `PhotoInfo.SmallUrl` (`&small=true`): a version that covers 600 × 750 px, made with SkiaSharp and turned as the EXIF data says,
  kept only in memory (`Services/SmallPhotos.cs`); the original is served if it is small already or cannot be read. Large views and the forms use the original.
  The person page shows the main photo large and, if there are several, miniatures of all below it; a click on one shows it large.
  The family view cards show the main photo as a miniature (64 × 80 px, almost as high as the card; `PersonService.GetPhotosOfAllAsync`);
  hovering over it opens a box with all photos of the person, 4.5 times as large (`--grow`), in their order from the left with their dates, smaller if they do not fit into the window (`data-hover-photos`, `wwwroot/hover-text.js`).
  When a photo was taken (or else scanned) is read from its EXIF data (`Services/JpegDate.cs`), not stored in the database but kept in memory per photo file (`Services/PhotoDateCache.cs`),
  part of `PhotoInfo.Created`, and shown when hovering over the picture,
  apart from the text of the person: in the family view as a caption right below each large picture (date and place of birth are in the title above them), on the person page at the mouse.
  Each photo has a field for a date of its own (`DateTaken`, stored like all dates, see `GenealogyDate`; in the forms typed in the language of the app), which goes before that of the file
  wherever the date of a photo is shown (`PersonHoverText.PhotoDay`); an untouched field keeps what is stored. It is in the JSON dump (version 9), not in the GEDCOM export, which has no photos.
  On the Media tab hovering over a photo shows what its file says about itself (`Components/PhotoMetadataText.cs`, in `data-hover`): when taken (with time) or scanned, camera,
  software, GPS position (0/0 means none), size in pixels (turned by the EXIF orientation) and bytes; read by `Services/JpegMetadata.cs`
  (which `JpegDate` also uses) from new photos directly and from saved ones by `PersonService.GetPhotoDetailsAsync`.
  Each chosen photo without such a date shows a warning in the person form and is only added after "Use it anyway"; Save refuses until each is decided.
- Marriages have photos too (wedding, common gravestone …): table `MarriagePhotos` (`MarriagePhoto`, deleted with the marriage), files named after both spouses (without a `FileName` `m<marriageId>-<UpdatedAt ticks>.jpg`), `GET /photos/marriage/{photoId}`,
  chosen in the marriage form, or below the spouse in the person form, with the same `PhotoInput`; `IPhoto` is what both kinds have in common, so files are read and deleted by `IPhoto.FileName`.
  The pages of both spouses show them after the person's own ones. In the family view the first one is at the rings (`.ring-photo`), and hovering over it shows all of them large and uncropped (`data-hover-large`).
