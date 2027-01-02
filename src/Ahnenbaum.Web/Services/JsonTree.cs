using System.Text.Json;
using System.Text.Json.Serialization;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// The JSON file, nested by ancestors: "people" lists everyone who has no children,
/// and each person holds their "father" and "mother", who hold theirs, and so on.
/// Everyone is written in full once. Where someone comes up again (the parents of siblings, a spouse),
/// the file points to them by a "key" that exists only in the file: <c>{"ref": 1}</c>, or <c>"spouse": 1</c>
/// in a marriage. Only people pointed to get a key; database ids are not written, so an import numbers everyone anew.
/// Last names are text, marriages and the photos (base64, the main one first) sit inside the person, a marriage with its own photos inside the first spouse.
/// "groups" lists the names of all groups; a person names the groups they belong to and their nicknames by group.
/// </summary>
public static partial class JsonTree
{
    private const string FormatName = "ahnenbaum";
    private const int CurrentVersion = 9;

    /// <summary>
    /// Files since version 2 can be imported: that one had all first names in one text ("firstName"),
    /// version 3 no "mainFirstName", version 4 no groups, version 5 at most one "photo" instead of "photos",
    /// version 6 no levels of certainty, version 7 no photos of marriages, version 8 no dates of photos.
    /// </summary>
    private const int OldestVersion = 2;

    private sealed record TreeFile
    {
        public string? Format { get; init; }
        public int Version { get; init; }
        public DateTime ExportedAt { get; init; }
        public List<string>? Groups { get; init; }
        public List<Node>? People { get; init; }
    }

    /// <summary>A person, or with <see cref="Ref"/> only a pointer to the person with that <see cref="Key"/>.</summary>
    private sealed record Node
    {
        public int? Ref { get; init; }
        public int? Key { get; init; }
        public List<string>? FirstNames { get; init; }

        /// <summary>The name the person goes by, if it is not the first one.</summary>
        public string? MainFirstName { get; init; }

        /// <summary>How sure each of the first names is; missing if all are.</summary>
        public List<Certainty>? FirstNameCertainties { get; init; }

        /// <summary>The other fields that are not sure; missing if all are.</summary>
        public FieldCertainties? Certainty { get; init; }

        /// <summary>Only in files of version 2.</summary>
        public string? FirstName { get; init; }
        public string? LastName { get; init; }
        public string? BirthName { get; init; }
        public Sex? Sex { get; init; }
        public string? BirthDate { get; init; }
        public string? BirthPlace { get; init; }
        public string? DeathDate { get; init; }
        public string? DeathPlace { get; init; }
        public string? Notes { get; init; }
        public List<MarriageNode>? Marriages { get; init; }
        public List<Photo>? Photos { get; init; }

        /// <summary>Only in files up to version 5, which had at most one photo per person.</summary>
        public Photo? Photo { get; init; }

        /// <summary>The names of the groups the person belongs to.</summary>
        public List<string>? Groups { get; init; }

        /// <summary>What the members of a group call the person, by the name of the group.</summary>
        public Dictionary<string, string>? Nicknames { get; init; }
        public Node? Father { get; init; }
        public Node? Mother { get; init; }
    }

    /// <summary>A marriage; <see cref="Spouse"/> is the key of the other spouse.</summary>
    private sealed record MarriageNode(int Spouse, string? Date, string? Place, bool Divorced, string? DivorceDate, List<Photo>? Photos = null);

    private sealed record Photo(DateTime UpdatedAt, byte[] Data, string? Date = null);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        // Every generation is two levels deeper.
        MaxDepth = 1024,
    };
}
