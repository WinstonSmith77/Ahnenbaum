using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;
using Microsoft.AspNetCore.Components;

namespace Ahnenbaum.Web.Components.Pages;

/// <summary>What the person form shows and holds until it is saved (see PersonEdit.Saving.cs).</summary>
public partial class PersonEdit
{
    [Parameter] public int? Id { get; set; }

    /// <summary>When adding a parent: the id of the child.</summary>
    [SupplyParameterFromQuery] public int? ChildOf { get; set; }

    /// <summary>"father" or "mother", together with <see cref="ChildOf"/>.</summary>
    [SupplyParameterFromQuery] public string? Role { get; set; }

    /// <summary>When adding a spouse: the id of the person they are married to.</summary>
    [SupplyParameterFromQuery] public int? SpouseOf { get; set; }

    private Person? person;
    private Person? child;
    private Person? spouseOf;
    private List<Person> possibleParents = [];
    private List<Person> possibleSpouses = [];
    private List<Person> possibleChildren = [];
    private List<Person> spouses = [];
    private List<Person> children = [];
    private List<LastName> lastNames = [];
    private List<string> places = [];
    private List<GroupInfo> groups = [];

    // The nickname of the person in each group, by group id; null or empty for none.
    private Dictionary<int, string?> nicknames = [];
    private string? newLastName;
    private string? newBirthName;
    private bool notFound;

    /// <summary>The row of buttons ("top" or "bottom") that asks whether to really delete.</summary>
    private string? confirmDeleteAt;
    private string? error;

    private string Heading => Id is null ? L["New person"] : L["Edit {0}", person?.FullName ?? ""];
    private string BackUrl => Id is not null ? LastView.Or($"person/{Id}") : child is not null ? $"person/{child.Id}" : spouseOf is not null ? $"person/{spouseOf.Id}" : "";

    // Whether everything is loaded. The form must not be shown before: a dropdown whose options change
    // after it appeared loses its selection in the browser and shows "none".
    private bool ready;

    protected override async Task OnParametersSetAsync()
    {
        ready = false;
        error = null;
        confirmDeleteAt = null;
        child = ChildOf is int childId ? await People.FindAsync(childId) : null;
        spouseOf = child is null && SpouseOf is int spouseId ? await People.FindAsync(spouseId) : null;

        if (Id is int id)
        {
            // Read first: a change while the rest is loading is noticed too.
            storedState = await People.GetPersonStateAsync(id);
            person = await People.FindAsync(id);
            notFound = person is null;
            if (person is not null)
            {
                person.BirthDate = GenealogyDate.Format(person.BirthDate);
                person.DeathDate = GenealogyDate.Format(person.DeathDate);
            }
        }
        else
        {
            person = new Person
            {
                Sex = Role == "mother" ? Sex.Female : Role == "father" ? Sex.Male : Sex.Unknown,
                LastNameId = Role == "father" ? child?.BirthNameId ?? child?.LastNameId : null,
            };
        }

        // Loaded once: parents, spouses and children are all chosen from everyone.
        var everyone = await People.GetAllAsync();
        possibleParents = PersonService.PossibleParents(everyone, Id);
        photo = Id is int photoOf ? new(await People.GetPhotosAsync(photoOf), await People.GetPhotoDetailsAsync(photoOf)) : new();
        possibleSpouses = everyone;
        possibleChildren = PersonService.PossibleChildren(everyone, Id);
        spouses = [];
        marriages.Clear();
        foreach (var (marriage, spouse) in Id is int pid ? await People.GetSpousesAsync(pid) : [])
        {
            // Shown in the reader's language; read back on save.
            marriage.Date = GenealogyDate.Format(marriage.Date);
            marriage.DivorceDate = GenealogyDate.Format(marriage.DivorceDate);
            spouses.Add(spouse);
            marriages[spouse.Id] = new(marriage, new(await People.GetMarriagePhotosAsync(marriage.Id), await People.GetMarriagePhotoDetailsAsync(marriage.Id)));
        }

        children = Id is int cid ? await People.GetChildrenAsync(cid) : [];
        lastNames = await People.GetLastNamesAsync();
        places = await People.GetPlacesAsync();
        groups = await Groups.GetAllAsync();
        var stored = Id is int nid ? await Groups.GetNicknamesOfPersonAsync(nid) : [];
        nicknames = groups.ToDictionary(g => g.Group.Id, g => stored.GetValueOrDefault(g.Group.Id));
        newLastName = null;
        newBirthName = null;
        leaving = false;
        tab = Tab.Details;
        savedState = person is null ? null : State();
        ready = true;
    }

    // What was stored when the form was opened, to tell whether it was changed in another tab since.
    private string? storedState;

    // What the form showed when it was opened, to tell whether anything was changed since.
    private string? savedState;
    private bool leaving;

    // Input typed into an inline "+ New person…" form that was not added yet.
    private readonly PendingInput pendingInput = new();

    protected override void OnInitialized() => pendingInput.Changed += () => _ = InvokeAsync(StateHasChanged);

    private bool HasChanges() => !leaving && savedState is not null && (pendingInput.Any || State() != savedState);

    private string State() => string.Join('\u001f', (object?[])
    [
        string.Join('\u001e', person!.FirstNames), person.MainFirstName, string.Join(',', person.FirstNameCertainties), person.Certainty, person.LastNameId, person.BirthNameId, person.Sex,
        person.BirthDate, person.BirthPlace, person.DeathDate, person.DeathPlace, person.Notes,
        person.FatherId, person.MotherId, newLastName, newBirthName,
        string.Join('\u001e', spouses.Select(p => $"{p.Id}={DetailsOf(p.Id).State}")), string.Join(',', children.Select(p => p.Id)),
        photo.State,
        string.Join('\u001e', nicknames.OrderBy(n => n.Key).Select(n => $"{n.Key}={n.Value?.Trim()}")),
    ]);

    /// <summary>
    /// People who can become a child: not an ancestor or one of the chosen parents, and without
    /// a father (or mother) yet, depending on the sex of the person being edited.
    /// </summary>
    private IEnumerable<Person> PossibleChildren => possibleChildren.Where(p =>
        p.Id != person!.Id && p.Id != person.FatherId && p.Id != person.MotherId &&
        (person.Sex == Sex.Male ? p.FatherId is null || p.FatherId == person.Id : p.MotherId is null || p.MotherId == person.Id));

    /// <summary>What was entered about the marriage with a spouse, applied on Save.</summary>
    private sealed record SpouseDetails(Marriage Marriage, PhotoChoice Photo)
    {
        /// <summary>For telling whether the form was changed.</summary>
        public string State => string.Join('\u001d', Marriage.Date, Marriage.Place, Marriage.Divorced, Marriage.DivorceDate, Photo.State);
    }

    // By the id of the spouse, a negative one for a new person. Kept when a spouse is removed, in case they are chosen again.
    private readonly Dictionary<int, SpouseDetails> marriages = [];

    private SpouseDetails DetailsOf(int spouseId)
    {
        if (!marriages.TryGetValue(spouseId, out var details))
        {
            marriages[spouseId] = details = new(new Marriage(), new PhotoChoice());
        }

        return details;
    }

    // People typed in with "+ New person…" get negative ids until they are saved together with this person.
    private readonly Dictionary<int, (Person Person, string? NewLastName)> drafts = [];
    private int nextDraftId = -1;

    // The photos: saved ones and newly chosen ones, in their order (see PhotoInput). Applied on Save.
    private PhotoChoice photo = new();

    private enum Tab { Details, Media }

    // The tab shown: Details when the form opens, Media holds the photos and the notes.
    private Tab tab;

    private Person? FindDraft(int id) => drafts.TryGetValue(id, out var draft) ? draft.Person : null;

    private Person CreateDraft(NewPersonDraft d)
    {
        var draft = new Person
        {
            Id = nextDraftId--,
            FirstNames = d.FirstNames,
            MainFirstName = d.MainFirstName,
            FirstNameCertainties = d.FirstNameCertainties,
            Certainty = d.Certainty,
            LastNameId = d.LastNameId,
            Sex = d.Sex,
            BirthDate = d.BirthDate,
            // Only for showing the name until it is saved.
            LastName = d.NewLastName is not null ? new LastName { Name = d.NewLastName } : lastNames.FirstOrDefault(n => n.Id == d.LastNameId),
        };
        drafts[draft.Id] = (draft, d.NewLastName);
        return draft;
    }
}
