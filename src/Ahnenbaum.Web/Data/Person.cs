using System.ComponentModel.DataAnnotations;

namespace Ahnenbaum.Web.Data;

public enum Sex
{
    Unknown = 0,
    Male = 1,
    Female = 2,
}

public class Person
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Please enter a first name.")]
    [MaxLength(200)]
    public string FirstName { get; set; } = "";

    public int? LastNameId { get; set; }
    public LastName? LastName { get; set; }

    /// <summary>The last name at birth, if it differs from <see cref="LastName"/>.</summary>
    public int? BirthNameId { get; set; }
    public LastName? BirthName { get; set; }

    public Sex Sex { get; set; }

    /// <summary>Free text, so that vague dates like "about 1850" are possible.</summary>
    [MaxLength(100)]
    public string? BirthDate { get; set; }

    [MaxLength(200)]
    public string? BirthPlace { get; set; }

    [MaxLength(100)]
    public string? DeathDate { get; set; }

    [MaxLength(200)]
    public string? DeathPlace { get; set; }

    public string? Notes { get; set; }

    public int? FatherId { get; set; }
    public Person? Father { get; set; }

    public int? MotherId { get; set; }
    public Person? Mother { get; set; }

    public string FullName => LastName is null ? FirstName : $"{FirstName} {LastName.Name}";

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
