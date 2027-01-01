using System.ComponentModel.DataAnnotations;

namespace Ahnenbaum.Web.Data;

/// <summary>
/// A photo of a couple, e.g. of their wedding or their gravestone; a marriage can have several. Like <see cref="PersonPhoto"/>,
/// but its file is named after both spouses (see <see cref="PhotoNames"/>).
/// </summary>
public class MarriagePhoto : IPhoto
{
    public int Id { get; set; }

    public int MarriageId { get; set; }
    public Marriage? Marriage { get; set; }

    /// <summary>When the photo was added (unique per marriage): part of the file name of one without a <see cref="SavedName"/>.</summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>The order of the couple's photos; the first one is shown at the rings in the family view.</summary>
    public int Position { get; set; }

    /// <summary>The name of its file (see <see cref="PhotoNames"/>), or null for one still named after owner and time.</summary>
    public string? SavedName { get; set; }

    /// <summary>When it was taken, as entered, e.g. "ABT 1987" (see <see cref="GenealogyDate"/>); null: what its file says.</summary>
    [MaxLength(Person.MaxDateLength)]
    public string? DateTaken { get; set; }

    public string FileName => SavedName ?? PhotoFiles.MarriageFileName(MarriageId, UpdatedAt);
}
