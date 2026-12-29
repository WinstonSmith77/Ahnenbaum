using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Web.Components.Pages;

/// <summary>Saving and deleting in the person form.</summary>
public partial class PersonEdit
{
    /// <summary>Leaves the form after saving or deleting, without asking.</summary>
    private void Leave(string url)
    {
        leaving = true;
        Navigation.NavigateTo(url);
    }

    private readonly OneAtATime saving = new();

    private async Task SaveAsync()
    {
        string? next = null;
        var restore = Remember();
        await History.RecordOrRevertAsync(Id is null ? ChangeHistory.AddPerson : ChangeHistory.EditPerson,
            async () => (await People.FindAsync(person!.Id))?.FullName ?? person.FullName,
            async () =>
            {
                next = await SaveAllAsync();
                if (next is not null)
                {
                    await People.DeleteUnusedLastNamesAsync();
                }

                return next is not null;
            });
        if (next is not null)
        {
            Leave(next);
        }
        else
        {
            restore();
        }
    }

    /// <summary>
    /// Returns what puts the form back as it is now. After an error nothing is stored (see <see cref="ChangeHistory.RecordOrRevertAsync"/>),
    /// so the form must not refer to the people and names saved until then.
    /// </summary>
    private Action Remember()
    {
        var p = person!;
        var (id, lastName, birthName, father, mother) = (p.Id, p.LastNameId, p.BirthNameId, p.FatherId, p.MotherId);
        var (typedLastName, typedBirthName, names, parents) = (newLastName, newBirthName, lastNames, possibleParents);
        var open = drafts.Select(d => (d.Key, d.Value, d.Value.Person.LastNameId)).ToList();
        return () =>
        {
            (p.Id, p.LastNameId, p.BirthNameId, p.FatherId, p.MotherId) = (id, lastName, birthName, father, mother);
            (newLastName, newBirthName, lastNames, possibleParents) = (typedLastName, typedBirthName, names, parents);
            foreach (var (key, draft, draftLastName) in open)
            {
                (draft.Person.Id, draft.Person.LastNameId) = (key, draftLastName);
                drafts[key] = draft;
            }
        };
    }

    /// <summary>Returns the page to go on with, or null after an error.</summary>
    private async Task<string?> SaveAllAsync()
    {
        if (photo.Unfinished is { } unfinished)
        {
            error = unfinished;
            tab = Tab.Media;
            return null;
        }

        if (spouses.Select(s => DetailsOf(s.Id).Photo.Unfinished).FirstOrDefault(u => u is not null) is { } unfinishedOfCouple)
        {
            error = unfinishedOfCouple;
            tab = Tab.Details;
            return null;
        }

        if (pendingInput.Any)
        {
            error = "You have typed in a new person, but not added them yet. Please choose “Add” or “Cancel” there first.";
            tab = Tab.Details;
            return null;
        }

        // Nothing else is saved meanwhile, as this runs inside History.RecordOrRevertAsync. Someone deleted is reported by SaveAsync.
        if (Id is int id && await People.GetPersonStateAsync(id) is { } storedNow && storedNow != storedState)
        {
            error = PersonService.Outdated;
            return null;
        }

        if (string.IsNullOrWhiteSpace(newLastName) && newLastName is not null ||
            string.IsNullOrWhiteSpace(newBirthName) && newBirthName is not null)
        {
            error = "Please type the new last name, or choose one from the list.";
            tab = Tab.Details;
            return null;
        }

        if (await Groups.FindNicknameConflictAsync(nicknames) is { } conflict)
        {
            error = L["“{0}” and “{1}” call this person by different nicknames, but {2} belongs to both groups. Give both groups the same nickname, or leave one empty.",
                conflict.Group1, conflict.Group2, conflict.Member];
            tab = Tab.Details;
            return null;
        }

        // New names are added to the list first; an existing spelling is reused.
        if (newLastName is not null || newBirthName is not null)
        {
            if (newLastName is not null)
            {
                person!.LastNameId = await People.GetOrAddLastNameAsync(newLastName);
            }

            if (newBirthName is not null)
            {
                person!.BirthNameId = await People.GetOrAddLastNameAsync(newBirthName);
            }

            newLastName = newBirthName = null;
            lastNames = await People.GetLastNamesAsync();
        }

        // Looked up now, as new spouses get their real ids when they are saved.
        var ofSpouses = spouses.ConvertAll(s => (Spouse: s, Details: DetailsOf(s.Id)));

        // Each step runs only if the ones before it succeeded.
        error = On(Tab.Details, await SaveDraftsAsync() ?? await People.SaveAsync(person!))
            ?? On(Tab.Media, await photo.SaveAsync(People, person!.Id))
            ?? On(Tab.Details, await Groups.SetNicknamesAsync(person!.Id, nicknames));
        if (error is not null)
        {
            return null;
        }

        if (Id is null && child is not null)
        {
            // Read again, so that changes made in another tab since then are kept.
            var storedChild = await People.FindAsync(child.Id) ?? child;
            if (Role == "mother" ? storedChild.MotherId != child.MotherId : storedChild.FatherId != child.FatherId)
            {
                error = PersonService.Outdated;
                return null;
            }

            if (Role == "mother")
            {
                storedChild.MotherId = person!.Id;
            }
            else
            {
                storedChild.FatherId = person!.Id;
            }

            error = await People.SaveAsync(storedChild);
            if (error is not null)
            {
                return null;
            }

            return $"person/{child.Id}";
        }

        if (Id is null && spouseOf is not null)
        {
            // Continue with the marriage, so that its date and place can be entered right away.
            var marriage = new Marriage { Person1Id = spouseOf.Id, Person2Id = person!.Id };
            error = await People.SaveMarriageAsync(marriage);
            if (error is not null)
            {
                return null;
            }

            return $"marriage/{marriage.Id}/edit?personId={spouseOf.Id}";
        }

        error = On(Tab.Details, await People.SetChildrenAsync(person!.Id, person.Sex, children.Select(c => c.Id).ToList())
            ?? await People.SetSpousesAsync(person.Id, spouses.Select(s => s.Id).ToList())
            ?? await SaveMarriagesAsync(ofSpouses));
        if (error is not null)
        {
            return null;
        }

        // A new person is shown; after editing it goes on where the form was opened.
        return Id is null ? $"person/{person!.Id}" : BackUrl;
    }

    /// <summary>Switches to the tab where the problem is, if there is one, and returns it.</summary>
    private string? On(Tab where, string? problem)
    {
        if (problem is not null)
        {
            tab = where;
        }

        return problem;
    }

    /// <summary>Saves the details entered below each spouse; the marriages themselves exist by now.</summary>
    private async Task<string?> SaveMarriagesAsync(List<(Person Spouse, SpouseDetails Details)> ofSpouses)
    {
        foreach (var (marriage, spouse) in await People.GetSpousesAsync(person!.Id))
        {
            var (entered, photos) = ofSpouses.Single(s => s.Spouse.Id == spouse.Id).Details;
            (marriage.Date, marriage.Place, marriage.Divorced, marriage.DivorceDate) = (entered.Date, entered.Place, entered.Divorced, entered.DivorceDate);
            if ((await People.SaveMarriageAsync(marriage) ?? await photos.SaveOfMarriageAsync(People, marriage.Id)) is { } problem)
            {
                return problem;
            }
        }

        return null;
    }

    private async Task DeleteAsync()
    {
        // The name as saved, not as changed in the form.
        var name = (await People.FindAsync(Id!.Value))?.FullName ?? "";
        await History.RecordAsync(ChangeHistory.DeletePerson, () => Task.FromResult(name),
            () => People.DeleteAsync(Id!.Value));
        Leave(LastView.AfterDeleting(Id!.Value));
    }

    /// <summary>Saves the new people this person refers to and puts their real ids in place of the temporary ones.</summary>
    private async Task<string?> SaveDraftsAsync()
    {
        var used = person!.ParentIds
            .Concat(spouses.Select(s => s.Id)).Concat(children.Select(c => c.Id))
            .Where(drafts.ContainsKey).Distinct().ToList();

        foreach (var tempId in used)
        {
            var (draft, newLastName) = drafts[tempId];
            if (newLastName is not null)
            {
                draft.LastNameId = await People.GetOrAddLastNameAsync(newLastName);
            }

            draft.Id = 0;
            var error = await People.SaveAsync(draft);
            if (error is not null)
            {
                draft.Id = tempId;
                return error;
            }

            // The spouse and child lists hold the same objects, so only the parent ids need replacing.
            drafts.Remove(tempId);
            if (person.FatherId == tempId)
            {
                person.FatherId = draft.Id;
            }

            if (person.MotherId == tempId)
            {
                person.MotherId = draft.Id;
            }
        }

        if (used.Count > 0)
        {
            lastNames = await People.GetLastNamesAsync();
            possibleParents = await People.GetPossibleParentsAsync(Id);
        }

        return null;
    }
}
