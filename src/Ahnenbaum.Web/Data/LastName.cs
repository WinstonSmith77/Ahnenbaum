using System.ComponentModel.DataAnnotations;

namespace Ahnenbaum.Web.Data;

/// <summary>A family name that people can share, as last name or birth name. Unique, ignoring case.</summary>
public class LastName
{
    public const int MaxNameLength = 200;

    public int Id { get; set; }

    [Required]
    [MaxLength(MaxNameLength)]
    public string Name { get; set; } = "";
}
