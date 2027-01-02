// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Workbench.Graphs;

/// <summary>How a <see cref="GraphCurve"/> goes; its shader knows each by its number.</summary>
internal enum CurveWay
{
    /// <summary>A wire: out of its beginning to the right, and into its end from the left.</summary>
    Sideways,
    Straight,
    /// <summary>Out to the right and back from there.</summary>
    Round,
}

/// <summary>The way of a wire from an output to an input, or that of an arrow.</summary>
internal readonly struct GraphCurve
{
    private const int Parts = 24;

    /// <summary>A wire: it leaves both its ends sideways.</summary>
    public GraphCurve(Vector2 from, Vector2 to) : this(from, to, PullOf(to - from), CurveWay.Sideways) { }

    private GraphCurve(Vector2 from, Vector2 to, float pull, CurveWay way) => (From, To, Pull, Way) = (from, to, pull, way);

    public static GraphCurve Straight(Vector2 from, Vector2 to) => new(from, to, 0, CurveWay.Straight);
    /// <param name="pull">How far to the right it goes, and a bit less.</param>
    public static GraphCurve Round(Vector2 from, Vector2 to, float pull) => new(from, to, pull, CurveWay.Round);

    public Vector2 From { get; }
    public Vector2 To { get; }
    /// <summary>How far sideways its bends are pulled: by half the way where it goes on to the right, and farther out where it has to come back.</summary>
    public float Pull { get; }
    public CurveWay Way { get; }

    /// <summary>What its beginning and its end are bent to.</summary>
    private Vector2 Second => Way == CurveWay.Straight ? Vector2.Lerp(From, To, 1 / 3f) : From + new Vector2(Pull, 0);
    private Vector2 Third => Way == CurveWay.Straight ? Vector2.Lerp(From, To, 2 / 3f) : To + new Vector2(Way == CurveWay.Round ? Pull : -Pull, 0);

    private static float PullOf(Vector2 way)
    {
        const float LeastForward = 24, MostForward = 160, MostBack = 220;
        return way.X >= 0
            ? Math.Clamp(way.X / 2, MathF.Min(LeastForward, way.Length() / 3), MostForward)
            : MathF.Min(MostBack, LeastForward + -way.X / 2 + MathF.Abs(way.Y) / 8);
    }

    public Vector2 At(float share)
    {
        var back = 1 - share;
        return From * (back * back * back) + Second * (3 * back * back * share) + Third * (3 * back * share * share) + To * (share * share * share);
    }

    /// <summary>Which way it goes at a place of it, one long.</summary>
    public Vector2 WayAt(float share)
    {
        var back = 1 - share;
        var way = (Second - From) * (back * back) + (Third - Second) * (2 * back * share) + (To - Third) * (share * share);
        return way.LengthSquared() > 0 ? Vector2.Normalize(way) : Vector2.UnitX;
    }

    /// <summary>Whether a place is no farther from it than so much.</summary>
    public bool IsNear(Vector2 place, float reach)
    {
        var beside = new Vector2(Pull + reach, reach);
        var (least, most) = (Vector2.Min(From, To) - beside, Vector2.Max(From, To) + beside);
        if (place.X < least.X || place.Y < least.Y || place.X > most.X || place.Y > most.Y) return false;
        if (Way == CurveWay.Straight) return Distance(place, From, To) <= reach;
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
