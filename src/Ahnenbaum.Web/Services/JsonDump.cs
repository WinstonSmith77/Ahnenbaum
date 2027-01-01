using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// All data, flat and linked by ids, as the import checks and writes it.
/// The file itself is nested by ancestors, see <see cref="JsonTree"/>.
/// </summary>
public record JsonDump
{
    public DateTime ExportedAt { get; init; }
    public List<DumpLastName> LastNames { get; init; } = [];
    public List<DumpPerson> People { get; init; } = [];
    public List<DumpMarriage> Marriages { get; init; } = [];
    public List<DumpPhoto> Photos { get; init; } = [];
    public List<DumpMarriagePhoto> MarriagePhotos { get; init; } = [];
    public List<DumpGroup> Groups { get; init; } = [];
    public List<DumpGroupMember> GroupMembers { get; init; } = [];
    public List<DumpNickname> Nicknames { get; init; } = [];
}

public record DumpLastName(int Id, string Name);

public record DumpPerson(
    int Id, List<string> FirstNames, string? MainFirstName, int? LastNameId, int? BirthNameId, Sex Sex,
    string? BirthDate, string? BirthPlace, string? DeathDate, string? DeathPlace, string? Notes,
    int? FatherId, int? MotherId, List<Certainty> FirstNameCertainties, FieldCertainties Certainty);

public record DumpMarriage(
    int Id, int Person1Id, int Person2Id, string? Date, string? Place, bool Divorced, string? DivorceDate);

/// <summary>A photo; the photos of a person are listed in their order, the main one first.</summary>
public record DumpPhoto(int PersonId, DateTime UpdatedAt, byte[] Data, string? Date = null);

/// <summary>A photo of a couple; also listed in their order.</summary>
public record DumpMarriagePhoto(int MarriageId, DateTime UpdatedAt, byte[] Data, string? Date = null);

public record DumpGroup(int Id, string Name);

public record DumpGroupMember(int GroupId, int PersonId);

public record DumpNickname(int GroupId, int PersonId, string Name);
