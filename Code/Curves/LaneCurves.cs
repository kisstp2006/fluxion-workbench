// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

/// <summary>Draws curves in the rows of a line of time, each over the whole height of its row whatever its values are, all of them in one call. They are told once, and again only when any of them is another; where they
/// are scrolled and zoomed to is told in each frame with <see cref="See"/>.
/// <code>
/// _curves.Clear();
/// _curves.Add(curve, ways, top: row * RowHeight + 4, height: RowHeight - 8, first: 0, last: length);
/// …
/// _curves.See(sight, down);
/// pass.Shade(_curves);
/// </code></summary>
public sealed class LaneCurves : IOwnShading, IDisposable
{
    private const float LineWidth = 1.5f;

    private readonly CurveLines _lines = new() { Width = LineWidth };
    private readonly List<CurveBend> _pieces = [];

    /// <summary>How many pieces of curves there are.</summary>
    public int Count => _lines.Count;

    public void Clear() => _lines.Clear();

    /// <param name="ways">The ways from key to key that have a name.</param>
    /// <param name="top">Where it stands across the time, in units of the window from the top of all rows.</param>
    /// <param name="first">The curve has its first value from here on, and its last one until <paramref name="last"/>.</param>
    public void Add(ValueCurve curve, IReadOnlyList<CurveWay> ways, float top, float height, float first, float last)
    {
        ArgumentNullException.ThrowIfNull(curve);
        if (curve.Keys.Count == 0) return;
        _pieces.Clear();
        var (from, to) = (curve.Keys[0], curve.Keys[^1]);
        if (first < from.Time) _pieces.Add(CurveBend.Straight(new(first, from.Value), new(from.Time, from.Value)));
        for (var key = 0; key < curve.Keys.Count - 1; key++) curve.Pieces(key, ways, _pieces);
        if (last > to.Time) _pieces.Add(CurveBend.Straight(new(to.Time, to.Value), new(last, to.Value)));
        var (least, most) = (from.Value, from.Value);
        foreach (var piece in _pieces)
        {
            var (low, high) = piece.Reach;
            (least, most) = (MathF.Min(least, low), MathF.Max(most, high));
        }
        // What never changes goes along the middle.
        var (span, middle) = (most - least, top + height / 2);
        Vector2 Placed(Vector2 at) => new(at.X, span > 0 ? top + height * (most - at.Y) / span : middle);
        foreach (var piece in _pieces) _lines.Add(new CurveBend(Placed(piece.From), Placed(piece.First), Placed(piece.Second), Placed(piece.To)), curve.Color);
    }

    /// <summary>What of them is in sight.</summary>
    /// <param name="down">How far the rows are scrolled down, in units of the window.</param>
    public void See(AxisSight time, double down) => _lines.See(time, down);

    void IOwnShading.Draw(GraphicsDevice graphics, in OwnPlace place) => ((IOwnShading)_lines).Draw(graphics, place);

    public void Dispose() => _lines.Dispose();
}
