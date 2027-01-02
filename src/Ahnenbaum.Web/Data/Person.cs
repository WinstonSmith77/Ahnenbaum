using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Ahnenbaum.Web.Data;

public enum Sex
{
    Unknown = 0,
    Male = 1,
    Female = 2,
}

public class Person
{
    /// <summary>The longest of all first names together.</summary>
    public const int MaxFirstNameLength = 200;

    /// <summary>The longest text for a date, also of a marriage.</summary>
    public const int MaxDateLength = 100;

    /// <summary>The longest name of a place, also of a marriage.</summary>
    public const int MaxPlaceLength = 200;

    /// <summary>The longest notes. A longer text would not fit into one message of the browser (<see cref="MaxMessageBytes"/>).</summary>
    public const int MaxNotesLength = 100_000;

    /// <summary>Enough for the longest notes: at most three bytes per character, or six for the rare ones written as \u0000.</summary>
    public const int MaxMessageBytes = 1024 * 1024;

    public int Id { get; set; }

    /// <summary>The first names in their order, stored as a JSON array.</summary>
#pragma warning disable CA2227 // The form replaces the whole list.
    public List<string> FirstNames { get; set; } = [];
#pragma warning restore CA2227

    /// <summary>The one of <see cref="FirstNames"/> the person goes by; null for the first of them.</summary>
    [MaxLength(MaxFirstNameLength)]
    public string? MainFirstName { get; set; }

    /// <summary>How sure each of <see cref="FirstNames"/> is, in the same order; empty if all are sure.</summary>
#pragma warning disable CA2227 // The form replaces the whole list.
    public List<Certainty> FirstNameCertainties { get; set; } = [];
#pragma warning restore CA2227

    /// <summary>How sure the other fields are.</summary>
    public FieldCertainties Certainty { get; set; } = new();

    public Certainty CertaintyOfFirstName(int index) => FirstNameCertainties.ElementAtOrDefault(index);

    /// <summary>The levels as they are stored: only those of the names that are not empty, and none at all if everything is sure.</summary>
    public static List<Certainty> CleanFirstNameCertainties(IEnumerable<string?> names, IReadOnlyList<Certainty> levels)
    {
        var kept = names.Select((name, i) => (name, Level: levels.ElementAtOrDefault(i))).Where(n => !string.IsNullOrWhiteSpace(n.name)).Select(n => n.Level).ToList();
        return kept.TrueForAll(level => level == Data.Certainty.Sure) ? [] : kept;
    }

    /// <summary>The levels of the fields as they are stored: an empty field has nothing to doubt.</summary>
    private FieldCertainties CleanCertainty() => new()
    {
        LastName = LastNameId is null ? default : Certainty.LastName,
        BirthName = BirthNameId is null ? default : Certainty.BirthName,
        Sex = Sex == Sex.Unknown ? default : Certainty.Sex,
        BirthDate = string.IsNullOrWhiteSpace(BirthDate) ? default : Certainty.BirthDate,
        BirthPlace = string.IsNullOrWhiteSpace(BirthPlace) ? default : Certainty.BirthPlace,
        DeathDate = string.IsNullOrWhiteSpace(DeathDate) ? default : Certainty.DeathDate,
        DeathPlace = string.IsNullOrWhiteSpace(DeathPlace) ? default : Certainty.DeathPlace,
    };

    /// <summary>The person as they are stored: names and texts trimmed, null instead of empty ones, and no doubts about what is empty. Without the relatives themselves, only their ids.</summary>
    public Person CleanCopy()
    {
        var firstNames = CleanFirstNames(FirstNames);
        return new()
        {
            Id = Id,
            FirstNames = firstNames,
            MainFirstName = CleanMainFirstName(firstNames, MainFirstName),
            FirstNameCertainties = CleanFirstNameCertainties(FirstNames, FirstNameCertainties),
            Certainty = CleanCertainty(),
            LastNameId = LastNameId,
            BirthNameId = BirthNameId,
            Sex = Sex,
            BirthDate = BirthDate.NullIfBlank(),
            BirthPlace = BirthPlace.NullIfBlank(),
            DeathDate = DeathDate.NullIfBlank(),
            DeathPlace = DeathPlace.NullIfBlank(),
            Notes = Notes.NullIfBlank(),
            FatherId = FatherId,
            MotherId = MotherId,
        };
    }

    /// <summary>All first names in one text, e.g. "Johann Georg". Setting it splits the text at the spaces.</summary>
    [NotMapped]
    [Required(ErrorMessage = "Please enter a first name.")]
    [MaxLength(MaxFirstNameLength, ErrorMessage = "The first names are too long (at most 200 characters).")]
    public string FirstName
    {
        get => string.Join(' ', FirstNames);
        set => FirstNames = SplitFirstNames(value);
    }

    public static List<string> SplitFirstNames(string? text) =>
        [.. (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>The main name as it is stored: null unless it is one of the names, but not the first.</summary>
    public static string? CleanMainFirstName(IReadOnlyList<string> names, string? main) =>
        main?.Trim() is { } name && names.Contains(name) && names[0] != name ? name : null;

    /// <summary>The names trimmed and without empty ones.</summary>
    public static List<string> CleanFirstNames(IEnumerable<string?> names) =>
        [.. names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim())];

    public int? LastNameId { get; set; }
    public LastName? LastName { get; set; }

    /// <summary>The last name at birth, if it differs from <see cref="LastName"/>.</summary>
    public int? BirthNameId { get; set; }
    public LastName? BirthName { get; set; }

    /// <summary>The birth name if it is another one than the last name, for "née …". Someone can have the same name recorded as both.</summary>
    [NotMapped]
    public LastName? OtherBirthName => BirthName?.Name == LastName?.Name ? null : BirthName;

    public Sex Sex { get; set; }

    /// <summary>A GEDCOM date value like "12 MAR 1850" or "ABT 1850", see <see cref="GenealogyDate"/>. An unclear older one is kept as it was typed.</summary>
    [MaxLength(MaxDateLength)]
    public string? BirthDate { get; set; }

    [MaxLength(MaxPlaceLength)]
    public string? BirthPlace { get; set; }

    [MaxLength(MaxDateLength)]
    public string? DeathDate { get; set; }

    [MaxLength(MaxPlaceLength)]
    public string? DeathPlace { get; set; }

    /// <summary>Free text of at most <see cref="MaxNotesLength"/> characters. Without an attribute, which would change the model and need a migration.</summary>
    public string? Notes { get; set; }

    public int? FatherId { get; set; }
    public Person? Father { get; set; }

    public int? MotherId { get; set; }
    public Person? Mother { get; set; }

    /// <summary>The ids of the recorded parents, the father first. Not usable in database queries.</summary>
    public IEnumerable<int> ParentIds => new[] { FatherId, MotherId }.OfType<int>();

    public string FullName => LastName is null ? FirstName : $"{FirstName} {LastName.Name}";

    /// <summary>The first name the person goes by.</summary>
    public string CallName => CleanMainFirstName(FirstNames, MainFirstName) ?? FirstNames.FirstOrDefault() ?? "";

    /// <summary>The main first name and the last name, as shown in the family view.</summary>
    public string ShortName => LastName is null ? CallName : $"{CallName} {LastName.Name}";

    /// <summary>The <see cref="ShortName"/> with a nickname between the names, e.g. Sven “Opa” Meyer, in the quotation marks of the UI language.</summary>
    public string ShortNameWith(string? nickname) => WithNickname(CallName, nickname);

    /// <summary>The <see cref="FullName"/> with a nickname between the names, e.g. Sven Karl “Opa” Meyer.</summary>
    public string FullNameWith(string? nickname) => WithNickname(FirstName, nickname);

    private string WithNickname(string firstNames, string? nickname) => string.IsNullOrWhiteSpace(nickname)
        ? LastName is null ? firstNames : $"{firstNames} {LastName.Name}"
        : string.Join(' ', new[] { firstNames, QuotedText.Quote(nickname.Trim()), LastName?.Name }.OfType<string>());

    public string LifeDates
    {
        get
        {
            var birth = string.IsNullOrWhiteSpace(BirthDate) ? null : $"* {GenealogyDate.Format(BirthDate)}";
            var death = string.IsNullOrWhiteSpace(DeathDate) ? null : $"† {GenealogyDate.Format(DeathDate)}";
            return string.Join("  ", new[] { birth, death }.Where(s => s is not null));
        }
    }
}
