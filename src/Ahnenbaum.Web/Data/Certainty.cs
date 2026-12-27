using System.Text.Json.Serialization;

namespace Ahnenbaum.Web.Data;

/// <summary>How sure it is that a recorded value is right.</summary>
public enum Certainty
{
    Sure = 0,

    /// <summary>The value is right, but perhaps written differently, e.g. "Meyer" or "Maier".</summary>
    SpellingDoubts = 1,

    /// <summary>The value itself may be wrong.</summary>
    Doubts = 2,
}

/// <summary>
/// The certainty of each field of a person except the first names, which have one each (<see cref="Person.FirstNameCertainties"/>).
/// Relatives have none. In JSON only what is not sure is written.
/// </summary>
public record FieldCertainties
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Certainty LastName { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Certainty BirthName { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Certainty Sex { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Certainty BirthDate { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Certainty BirthPlace { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Certainty DeathDate { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Certainty DeathPlace { get; set; }

    /// <summary>Every field with the name it has in the UI (a text key), in the order of the form.</summary>
    public IEnumerable<(string Field, Certainty Level)> All() =>
    [
        ("Last name", LastName), ("Birth name", BirthName), ("Sex", Sex), ("Date of birth", BirthDate), ("Place of birth", BirthPlace),
        ("Date of death", DeathDate), ("Place of death", DeathPlace),
    ];
}
