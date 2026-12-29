// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Workbench.Graphs;

/// <summary>Places for nodes that somebody wrote into a file and did not place: rows of them below all others.</summary>
public static class GraphPlaces
{
    private static readonly Vector2 Apart = new(240, 288);
    private const int InARow = 6;

    /// <param name="nodes">Those that <paramref name="isPlaced"/> says no of are given a place.</param>
    /// <param name="placed">Where the others stand.</param>
    public static void PlaceRest(List<GraphNode> nodes, Func<GraphNode, bool> isPlaced, IEnumerable<Vector2> placed)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(isPlaced);
        Vector2? from = null;
        var count = 0;
        for (var index = 0; index < nodes.Count; index++)
        {
            if (isPlaced(nodes[index])) continue;
            from ??= Below(placed);
            var at = from.Value + new Vector2(count % InARow, count++ / InARow) * Apart;
            if (nodes[index].At != at) nodes[index] = nodes[index] with { At = at };
        }
    }

    private static Vector2 Below(IEnumerable<Vector2> placed)
    {
        var (left, bottom) = (float.PositiveInfinity, float.NegativeInfinity);
        foreach (var at in placed) (left, bottom) = (Math.Min(left, at.X), Math.Max(bottom, at.Y));
        return float.IsFinite(left) ? new(left, bottom + Apart.Y) : default;
    }
}
