namespace Ahnenbaum.Web.Data;

/// <summary>What the photos of people and of marriages have in common.</summary>
public interface IPhoto
{
    int Id { get; }
    DateTime UpdatedAt { get; set; }
    int Position { get; set; }
    string? SavedName { get; set; }

    /// <summary>The name of its file in the folder of the photos.</summary>
    string FileName { get; }
}
