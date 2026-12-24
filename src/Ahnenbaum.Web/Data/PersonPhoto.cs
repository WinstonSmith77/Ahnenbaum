namespace Ahnenbaum.Web.Data;

/// <summary>
/// The photo of a person. The JPEG itself is a file in the folder "images" next to the database,
/// named after the person and <see cref="UpdatedAt"/> (see <see cref="PhotoFiles"/>).
/// </summary>
public class PersonPhoto
{
    /// <summary>Also the key: a person has at most one photo.</summary>
    public int PersonId { get; set; }
    public Person? Person { get; set; }

    /// <summary>When the photo was set: part of its file name, and tells browsers that an old copy is out of date.</summary>
    public DateTime UpdatedAt { get; set; }
}
