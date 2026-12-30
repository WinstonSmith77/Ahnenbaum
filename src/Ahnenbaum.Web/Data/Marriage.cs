using System.ComponentModel.DataAnnotations;

namespace Ahnenbaum.Web.Data;

/// <summary>A marriage or partnership between two people.</summary>
public class Marriage
{
    public int Id { get; set; }

    public int Person1Id { get; set; }
    public Person? Person1 { get; set; }

    public int Person2Id { get; set; }
    public Person? Person2 { get; set; }

    /// <summary>A GEDCOM date value, like the dates of a person.</summary>
    [MaxLength(Person.MaxDateLength)]
    public string? Date { get; set; }

    [MaxLength(Person.MaxPlaceLength)]
    public string? Place { get; set; }

    public bool Divorced { get; set; }

    [MaxLength(Person.MaxDateLength)]
    public string? DivorceDate { get; set; }

    /// <summary>The marriage as it is stored: texts trimmed, null instead of empty ones, and a date of divorce only with a divorce. Without the spouses themselves, only their ids.</summary>
    public Marriage CleanCopy() => new()
    {
        Id = Id,
        Person1Id = Person1Id,
        Person2Id = Person2Id,
        Date = Date.NullIfBlank(),
        Place = Place.NullIfBlank(),
        Divorced = Divorced,
        DivorceDate = Divorced ? DivorceDate.NullIfBlank() : null,
    };

    public int SpouseOf(int personId) => Person1Id == personId ? Person2Id : Person1Id;

    public bool Involves(int personId) => Person1Id == personId || Person2Id == personId;
}
