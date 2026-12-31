using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Web.Services;

/// <summary>A person placed on the family graph. X and Y are the top-left corner in pixels.</summary>
public record GraphCard(Person Person, int Generation, double X, double Y);

/// <summary>A line of the family graph as an SVG path.</summary>
public record GraphLine(string Path, bool IsSpouse, bool Dashed);

/// <summary>The marriage rings drawn on a spouse line; X and Y are their centre. <paramref name="SideBySide"/>: in the gap between two neighbouring cards.</summary>
public record GraphRing(Marriage Marriage, double X, double Y, bool SideBySide);

public record FamilyGraphLayout(
    IReadOnlyList<GraphCard> Cards, IReadOnlyList<GraphLine> Lines, IReadOnlyList<GraphRing> Rings, double Width, double Height,
    double CardWidth)
{
    internal Func<double, FamilyGraphLayout>? Redraw { get; init; }

    /// <summary>The same places with rounder or sharper lines (see <see cref="FamilyGraph.Build"/>), which is much faster than finding the places again.</summary>
    public FamilyGraphLayout WithRoundness(double roundness) => Redraw?.Invoke(roundness) ?? this;

    public static readonly FamilyGraphLayout Empty = new([], [], [], 0, 0, FamilyGraph.CardWidth);
}
