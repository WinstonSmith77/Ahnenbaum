using System.ComponentModel.DataAnnotations;

namespace Ahnenbaum.Web.Data;

/// <summary>A family name that people can share, as last name or birth name. Unique, ignoring case.</summary>
public class LastName
{
    public int Id { get; set; }

    [Required]
    [MaxLength(200)]
    public string Name { get; set; } = "";
}
