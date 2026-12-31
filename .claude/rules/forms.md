---
paths:
  - "src/Ahnenbaum.Web/Components/*Input*"
  - "src/Ahnenbaum.Web/Components/*Person*"
  - "src/Ahnenbaum.Web/Components/PeoplePicker.razor"
  - "src/Ahnenbaum.Web/Components/LastNameSelect.razor"
  - "src/Ahnenbaum.Web/Components/UnsavedChangesGuard.razor"
  - "src/Ahnenbaum.Web/Components/Pages/*Edit*"
  - "src/Ahnenbaum.Web/Components/Layout/MainLayout.razor"
  - "src/Ahnenbaum.Web/Services/LastView.cs"
  - "src/Ahnenbaum.Web/wwwroot/cancel.js"
  - "src/Ahnenbaum.Web/wwwroot/menus.js"
---

# Forms for people, marriages and groups

- The person form is in three files: `Pages/PersonEdit.razor` (the page itself), `PersonEdit.razor.cs` (what it loads and holds) and `PersonEdit.Saving.cs` (Save and Delete).
- The person form has Spouses and Children boxes (`Components/PeoplePicker.razor`), applied on save by
  `PersonService.SetSpousesAsync` / `SetChildrenAsync`; the Spouse box takes only one (`Max="1"`; people who already have several keep them), a new child gets the person as father or mother by their sex,
  and when that sex is changed the children follow (refused if they already have such a parent).
- Below each spouse the person form has the details of the marriage (`Components/MarriageFields.razor`, shared with the marriage form: date, place, divorce) and the photos of the couple, folded up (`<details>`).
  `PersonEdit` keeps them per spouse (`SpouseDetails`) and writes them on Save after `SetSpousesAsync` (`SaveMarriagesAsync`). The marriage form stays for the links from the person page and the start page.
- Save of the person form is all or nothing: after an error `History.RecordOrRevertAsync` takes back what was written, and `PersonEdit.Remember` puts the form back,
  so that it does not refer to people or names no longer stored.
- A full disk or a locked database must not end the page, as what was typed would be lost with it: every Save with typed input catches `StorageFailure.Is` (`Components/StorageFailure.cs`), shows `StorageFailure.NotSaved` and keeps the form.
  Deleting, undo and redo, and setting a position on the map show it too.
- Save refuses, with everything typed kept, what would lose input or data: while chosen photos are still being read or undated ones are undecided (`PhotoChoice.Unfinished`), while an inline
  `NewPersonForm` holds input that was not added (`PendingInput`), and when the person, marriage or group was changed in another tab since the form was opened (`PersonService.GetPersonStateAsync` / `GetMarriageStateAsync`, `GroupService.GetStateAsync`:
  all that the form writes, compared inside `RecordOrRevertAsync`). What a form newly writes must be added there.
- Save runs only once at a time (`Components/OneAtATime.cs`): a double click would add a second step for undo. The second click can also arrive after the first one has saved, while the form is still open: `SaveAsync` does nothing once the form is `leaving`.
  The question about unsaved changes (`UnsavedChangesGuard`) has no time limit: Blazor ends other calls to the browser after a minute, and the form would be lost with them.
- Calls to JavaScript that the page can do without go through `JS.TryInvokeAsync` (`Components/BrowserCalls.cs`).
- The inline form for a new relative (`NewPersonForm`) is filled with defaults from the person around it (a new father gets the birth name, if there is one).
  Only what differs from the defaults it opened with counts as input, and it stays open when adding becomes impossible, so that nothing typed is lost.
- The person form has two tabs: Details (names, dates, relatives, nicknames) and Media (photos and notes), both always in the page and only `hidden`,
  so that switching keeps all input. It opens on Details; a refused Save switches to the tab with the problem (photos → Media, everything else → Details).
- Beside each field with a level of certainty is a `Components/CertaintySelect.razor`, closed only its sign (green check mark, letter on a wavy line, question mark); it stands outside the `<label>` of the field.
- "+ New person…" in the Father/Mother dropdowns (`Components/ParentsInput.razor`) and both boxes opens `Components/NewPersonForm.razor` inline
  (that of the father and that of the mother can be open at the same time; choosing someone else in the dropdown closes it).
  The dropdowns offer only parents whose sex fits, but always the one recorded already, so that a wrong one can be removed.
  The new people are drafts with negative ids in `PersonEdit` until Save, which creates them first (`SaveDraftsAsync`).
- The person, marriage and group forms ask before leaving with unsaved changes (`Components/UnsavedChangesGuard.razor`, a `NavigationLock`; the browser's own question when closing the tab is in `wwwroot/unsaved-changes.js`, as that of `NavigationLock` logs an error when the page is already gone):
  each form compares `State()` with the state it was opened with, and leaves through `Leave(url)` after saving or deleting.
  Escape clicks the Cancel button marked `data-cancel` (`wwwroot/cancel.js`): that of an inline `NewPersonForm` the focus is in, else the page's;
  an open menu takes Escape first (`menus.js` calls `preventDefault`).
  Inline `NewPersonForm`s report typed input that was not added yet through the cascading `PendingInput`.
  A component that changes a list it is given (`PeoplePicker`) must tell the form (`SelectedChanged="StateHasChanged"`), as the browser's own question when closing the tab depends on the last rendering of the form.
- The person and marriage forms appear only when everything is loaded (`ready`): a dropdown whose options change after it appeared shows "none" instead of the stored value.
- After Save, Cancel or Delete an edit form returns to the view it was opened from (`Services/LastView.cs`, noted by `MainLayout`), e.g. the family tree;
  only a new person is shown on their own page.
