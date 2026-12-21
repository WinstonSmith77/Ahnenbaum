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

    /// <summary>Free text, like the dates of a person.</summary>
    [MaxLength(100)]
    public string? Date { get; set; }

    [MaxLength(200)]
    public string? Place { get; set; }

    public bool Divorced { get; set; }

    [MaxLength(100)]
    public string? DivorceDate { get; set; }

    public int SpouseOf(int personId) => Person1Id == personId ? Person2Id : Person1Id;

    public bool Involves(int personId) => Person1Id == personId || Person2Id == personId;
}
