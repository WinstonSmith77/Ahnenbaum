using System.ComponentModel.DataAnnotations;

namespace Ahnenbaum.Web.Data;

/// <summary>
/// A photo of a person; a person can have several. The JPEG itself is a file in the folder "images" next to the database,
/// named after the person (see <see cref="PhotoNames"/> and <see cref="PhotoFiles"/>).
/// </summary>
public class PersonPhoto : IPhoto
{
    public int Id { get; set; }

    public int PersonId { get; set; }
    public Person? Person { get; set; }

    /// <summary>
    /// When the photo was added (unique per person): part of the file name of one without a <see cref="SavedName"/>, and tells browsers that an old copy is out of date.
    /// </summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>The order of the person's photos; the first one is the main photo, shown in the family view.</summary>
    public int Position { get; set; }

    /// <summary>The name of its file (see <see cref="PhotoNames"/>), or null for one still named after owner and time.</summary>
    public string? SavedName { get; set; }

    /// <summary>When it was taken, as entered, e.g. "ABT 1987" (see <see cref="GenealogyDate"/>); null: what its file says.</summary>
    [MaxLength(Person.MaxDateLength)]
    public string? DateTaken { get; set; }

    public string FileName => SavedName ?? PhotoFiles.FileName(PersonId, UpdatedAt);
}
