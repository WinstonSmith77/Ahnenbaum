using System.ComponentModel.DataAnnotations;

namespace Ahnenbaum.Web.Data;

/// <summary>
/// Where a place is on the map. Places are plain text, so the name is the link to them.
/// Without a position the place was looked up but not found, and is not looked up again.
/// </summary>
public class PlacePosition
{
    public int Id { get; set; }

    [Required]
    [MaxLength(Person.MaxPlaceLength)]
    public string Name { get; set; } = "";

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }
}
