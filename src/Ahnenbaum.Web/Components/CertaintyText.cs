using Ahnenbaum.Web.Data;
using Microsoft.Extensions.Localization;

namespace Ahnenbaum.Web.Components;

/// <summary>How the level of certainty is shown: by a sign (green check mark, letter on a wavy line, question mark), by an underline, and in words.</summary>
public static class CertaintyText
{
    public static string Name(Certainty level, IStringLocalizer L) => level switch
    {
        Certainty.SpellingDoubts => L["Spelling doubts"],
        Certainty.Doubts => L["Doubts"],
        _ => L["Sure"],
    };

    /// <summary>The sign in the opened list, which can only show text; elsewhere it is a picture (wwwroot/certainty).</summary>
    public static string Sign(Certainty level) => level switch
    {
        Certainty.SpellingDoubts => "A〰️",
        Certainty.Doubts => "❓",
        _ => "✓",
    };

    /// <summary>The CSS class that underlines a text; empty if it is sure.</summary>
    public static string CssClass(Certainty level) => level switch
    {
        Certainty.SpellingDoubts => "spelling-doubts",
        Certainty.Doubts => "doubts",
        _ => "",
    };

    /// <summary>The least certain one, for a text made of several values.</summary>
    public static Certainty Lowest(params IEnumerable<Certainty> levels) => levels.DefaultIfEmpty().Max();

    /// <summary>What is not sure about a person, e.g. "Karl: Spelling doubts" and "Date of birth: Doubts".</summary>
    public static List<(string Text, Certainty Level)> Uncertain(Person p, IStringLocalizer L) =>
    [
        .. p.FirstNames.Select((name, i) => (Field: name, Level: p.CertaintyOfFirstName(i)))
            .Concat(p.Certainty.All().Select(f => (Field: L[f.Field].Value, f.Level)))
            .Where(f => f.Level != Certainty.Sure).Select(f => ($"{f.Field}: {Name(f.Level, L)}", f.Level)),
    ];
}
