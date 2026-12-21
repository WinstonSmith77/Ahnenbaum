namespace Ahnenbaum.Web.Data;

/// <summary>
/// The photo of a person, a JPEG stored as a blob. It has a table of its own,
/// so that loading people never loads the image data.
/// </summary>
public class PersonPhoto
{
    /// <summary>Also the key: a person has at most one photo.</summary>
    public int PersonId { get; set; }
    public Person? Person { get; set; }

    public byte[] Data { get; set; } = [];

    /// <summary>When the photo was set, also used to tell browsers that an old copy is out of date.</summary>
    public DateTime UpdatedAt { get; set; }
}
