using System.ComponentModel.DataAnnotations;

namespace Ahnenbaum.Web.Data;

public enum Geschlecht
{
    Unbekannt = 0,
    Maennlich = 1,
    Weiblich = 2,
}

public class Person
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Bitte einen Vornamen angeben.")]
    [MaxLength(200)]
    public string Vorname { get; set; } = "";

    [MaxLength(200)]
    public string Nachname { get; set; } = "";

    [MaxLength(200)]
    public string? Geburtsname { get; set; }

    public Geschlecht Geschlecht { get; set; }

    /// <summary>Freitext, damit auch ungenaue Angaben wie "um 1850" möglich sind.</summary>
    [MaxLength(100)]
    public string? Geburtsdatum { get; set; }

    [MaxLength(200)]
    public string? Geburtsort { get; set; }

    [MaxLength(100)]
    public string? Sterbedatum { get; set; }

    [MaxLength(200)]
    public string? Sterbeort { get; set; }

    public string? Notizen { get; set; }

    public int? VaterId { get; set; }
    public Person? Vater { get; set; }

    public int? MutterId { get; set; }
    public Person? Mutter { get; set; }

    public string VollerName => string.IsNullOrWhiteSpace(Nachname) ? Vorname : $"{Vorname} {Nachname}";

    public string Lebensdaten
    {
        get
        {
            var geburt = string.IsNullOrWhiteSpace(Geburtsdatum) ? null : $"* {Geburtsdatum}";
            var tod = string.IsNullOrWhiteSpace(Sterbedatum) ? null : $"† {Sterbedatum}";
            return string.Join("  ", new[] { geburt, tod }.Where(s => s is not null));
        }
    }
}
