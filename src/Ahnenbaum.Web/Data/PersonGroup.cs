using System.ComponentModel.DataAnnotations;

namespace Ahnenbaum.Web.Data;

/// <summary>A group of people, such as the grandchildren, who may call others by nicknames. Unique, ignoring case.</summary>
public class PersonGroup
{
    public const int MaxNameLength = 100;

    public int Id { get; set; }

    [Required]
    [MaxLength(MaxNameLength)]
    public string Name { get; set; } = "";
}

/// <summary>A person belonging to a group. Deleted together with either.</summary>
public class GroupMember
{
    public int Id { get; set; }

    public int GroupId { get; set; }
    public PersonGroup? Group { get; set; }

    public int PersonId { get; set; }
    public Person? Person { get; set; }
}

/// <summary>What the members of a group call a person, e.g. "Opa". At most one per group and person.</summary>
public class Nickname
{
    public const int MaxLength = 100;

    public int Id { get; set; }

    public int GroupId { get; set; }
    public PersonGroup? Group { get; set; }

    public int PersonId { get; set; }
    public Person? Person { get; set; }

    [Required]
    [MaxLength(MaxLength)]
    public string Name { get; set; } = "";
}
