// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Workbench.Curves;

/// <summary>A curve between two keys that a handle pulls: where it begins and ends, and the two places it is drawn towards. All of it in seconds and values.</summary>
public readonly record struct CurveBend(Vector2 From, Vector2 First, Vector2 Second, Vector2 To)
{
    private const float Third = 1 / 3f;
    /// <summary>A number that is as good as nought to divide by.</summary>
    private const double Nothing = 1e-12;

    /// <summary>The part between two keys, where a handle is missing as if one lay on the straight line, a third of the way along.</summary>
    public static CurveBend Between(in CurveKey before, in CurveKey after)
    {
        var (span, rise) = (after.Time - before.Time, after.Value - before.Value);
        var (away, back) = (before.Out ?? new(span * Third, rise * Third), after.In ?? new(-span * Third, -rise * Third));
        // No handle reaches beyond the other key, else there would be two values at one time.
        return new(new(before.Time, before.Value), new(before.Time + Math.Clamp(away.Time, 0, span), before.Value + away.Value), new(after.Time + Math.Clamp(back.Time, -span, 0), after.Value + back.Value), new(after.Time, after.Value));
    }

    public static CurveBend Straight(Vector2 from, Vector2 to) => new(from, Vector2.Lerp(from, to, Third), Vector2.Lerp(from, to, 2 * Third), to);

    /// <summary>The curve through four places, of which the two in the middle are at a third and at two thirds of the time.</summary>
    internal static CurveBend Through(Vector2 from, float atThird, float atTwoThirds, Vector2 to) => new(from,
        new(float.Lerp(from.X, to.X, Third), (-5 * from.Y + 18 * atThird - 9 * atTwoThirds + 2 * to.Y) / 6),
        new(float.Lerp(from.X, to.X, 2 * Third), (2 * from.Y - 9 * atThird + 18 * atTwoThirds - 5 * to.Y) / 6), to);

    /// <summary>The place at a share of the curve, which is not that share of its time.</summary>
    public Vector2 At(double share) => new((float)At(share, From.X, First.X, Second.X, To.X), (float)At(share, From.Y, First.Y, Second.Y, To.Y));

    private static double At(double share, double from, double first, double second, double to)
    {
        var left = 1 - share;
        return left * left * left * from + 3 * left * left * share * first + 3 * left * share * share * second + share * share * share * to;
    }

    /// <summary>The value at a time.</summary>
    public float ValueAt(double time) => (float)At(ShareAt(time), From.Y, First.Y, Second.Y, To.Y);

    /// <summary>The two parts before and after a time, which together go as it does.</summary>
    public (CurveBend Before, CurveBend After) SplitAt(double time)
    {
        var share = (float)ShareAt(time);
        var (one, middle, two) = (Vector2.Lerp(From, First, share), Vector2.Lerp(First, Second, share), Vector2.Lerp(Second, To, share));
        var (back, away) = (Vector2.Lerp(one, middle, share), Vector2.Lerp(middle, two, share));
        var at = Vector2.Lerp(back, away, share);
        return (new(From, one, back, at), new(at, away, two, To));
    }

    /// <summary>How much of the curve is behind at a time. It only goes on, so halving finds it.</summary>
    private double ShareAt(double time)
    {
        if (time <= From.X) return 0;
        if (time >= To.X) return 1;
        const int Halvings = 40;
        var (least, most) = (0d, 1d);
        for (var halving = 0; halving < Halvings; halving++)
        {
            var middle = (least + most) / 2;
            if (At(middle, From.X, First.X, Second.X, To.X) < time) least = middle;
            else most = middle;
        }
        return (least + most) / 2;
    }

    /// <summary>The least and the most value it goes through.</summary>
    public (float Least, float Most) Reach
    {
        get
        {
            var bend = this;
            var (least, most) = (MathF.Min(From.Y, To.Y), MathF.Max(From.Y, To.Y));
            // Where it turns, its slope is nought.
            double a = To.Y - From.Y + 3 * ((double)First.Y - Second.Y), b = 2 * ((double)From.Y - 2 * First.Y + Second.Y), c = (double)First.Y - From.Y;
            if (Math.Abs(a) < Nothing)
            {
                if (b != 0) Turn(-c / b);
            }
            else if (b * b - 4 * a * c is >= 0 and var under)
            {
                Turn((-b + Math.Sqrt(under)) / (2 * a));
                Turn((-b - Math.Sqrt(under)) / (2 * a));
            }
            return (least, most);

            void Turn(double share)
            {
                if (share is <= 0 or >= 1) return;
                var value = bend.At(share).Y;
                (least, most) = (MathF.Min(least, value), MathF.Max(most, value));
            }
        }
    }
}
