using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Components;

/// <summary>
/// Errors of the disk or the database, which any save can meet: a full disk, a file or database another program is using.
/// A page has to catch them: otherwise its connection ends, and with it everything typed in is lost.
/// </summary>
public static class StorageFailure
{
    /// <summary>What a form says (a UI text key).</summary>
    public const string NotSaved = "The data could not be saved. Maybe the disk is full or another program is using the database. Please try again.";

    public static bool Is(Exception e) => e is IOException or UnauthorizedAccessException or DbException or DbUpdateException;
}
