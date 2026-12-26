// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Workbench.Graphs;

/// <summary>The way of a wire from an output to an input: it leaves both sideways.</summary>
internal readonly struct GraphCurve(Vector2 from, Vector2 to)
{
    private const int Parts = 24;

    public Vector2 From { get; } = from;
    public Vector2 To { get; } = to;
    /// <summary>How far sideways its bends are pulled: by half the way where it goes on to the right, and farther out where it has to come back.</summary>
    public float Pull { get; } = PullOf(to - from);

    private static float PullOf(Vector2 way)
    {
        const float LeastForward = 24, MostForward = 160, MostBack = 220;
        return way.X >= 0
            ? Math.Clamp(way.X / 2, MathF.Min(LeastForward, way.Length() / 3), MostForward)
            : MathF.Min(MostBack, LeastForward + -way.X / 2 + MathF.Abs(way.Y) / 8);
    }

    public Vector2 At(float share)
    {
        var (back, side) = (1 - share, new Vector2(Pull, 0));
        return From * (back * back * back) + (From + side) * (3 * back * back * share) + (To - side) * (3 * back * share * share) + To * (share * share * share);
    }

    /// <summary>Whether a place is no farther from it than so much.</summary>
    public bool IsNear(Vector2 place, float reach)
    {
        var beside = new Vector2(Pull + reach, reach);
        var (least, most) = (Vector2.Min(From, To) - beside, Vector2.Max(From, To) + beside);
        if (place.X < least.X || place.Y < least.Y || place.X > most.X || place.Y > most.Y) return false;
        var before = From;
        for (var part = 1; part <= Parts; part++)
        {
            var next = At((float)part / Parts);
            if (Distance(place, before, next) <= reach) return true;
            before = next;
        }
        return false;
    }

    /// <summary>Whether a straight line goes across it.</summary>
    public bool Crosses(Vector2 first, Vector2 last)
    {
        var before = From;
        for (var part = 1; part <= Parts; part++)
        {
            var next = At((float)part / Parts);
            if (Side(first, last, before) != Side(first, last, next) && Side(before, next, first) != Side(before, next, last)) return true;
            before = next;
        }
        return false;
    }

    private static bool Side(Vector2 from, Vector2 to, Vector2 place) => (to.X - from.X) * (place.Y - from.Y) - (to.Y - from.Y) * (place.X - from.X) > 0;

    private static float Distance(Vector2 place, Vector2 from, Vector2 to)
    {
        var way = to - from;
        var share = way.LengthSquared() > 0 ? Math.Clamp(Vector2.Dot(place - from, way) / way.LengthSquared(), 0, 1) : 0;
        return Vector2.Distance(place, from + way * share);
    }
}
