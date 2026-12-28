// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Workbench.Curves;

/// <summary>A side of a key: the curve that comes in, that which goes out, or both.</summary>
[Flags]
public enum CurveSides { In = 1, Out = 2, Both = In | Out }

/// <summary>How a curve comes to a key or leaves it.</summary>
public enum CurveTurn
{
    /// <summary>Straight on.</summary>
    Straight,
    /// <summary>By a <see cref="CurveWay"/>.</summary>
    Way,
    /// <summary>By a handle, with no corner at the key; at the first and the last key it is level.</summary>
    Smooth,
    /// <summary>By a handle that lies anywhere.</summary>
    Free,
    /// <summary>The value waits for the next key.</summary>
    Steps,
}

/// <summary>What a curve is between its keys, how it turns at each of them, and what has to be changed to have it turn in another way.</summary>
public static class CurveTurns
{
    private const float Third = 1 / 3f;

    /// <summary>The curve's value at a time: that of the first key before it, and that of the last after it.</summary>
    public static float ValueAt(this ValueCurve curve, double time, IReadOnlyList<CurveWay> ways)
    {
        var keys = curve.Keys;
        if (keys.Count == 0) return 0;
        var after = curve.KeyAfter(time);
        if (after == 0) return keys[0].Value;
        var before = keys[after - 1];
        if (after == keys.Count || curve.Steps) return before.Value;
        var next = keys[after];
        if (IsBent(before, next)) return CurveBend.Between(before, next).ValueAt(time);
        var share = (float)((time - before.Time) / (next.Time - before.Time));
        return next.Way is null || ways.Find(next.Way) is not { } way ? float.Lerp(before.Value, next.Value, share)
            : way.Share is null ? before.Value : before.Value + (next.Value - before.Value) * way.Share(share);
    }

    /// <summary>The first key after a time; how many there are where none is.</summary>
    public static int KeyAfter(this ValueCurve curve, double time)
    {
        var (least, most) = (0, curve.Keys.Count);
        while (least < most)
        {
            var middle = (least + most) / 2;
            if (curve.Keys[middle].Time <= time) least = middle + 1;
            else most = middle;
        }
        return least;
    }

    internal static CurveWay? Find(this IReadOnlyList<CurveWay> ways, string id)
    {
        foreach (var way in ways)
            if (way.Id == id) return way;
        return null;
    }

    /// <summary>Whether a handle pulls the curve between two keys, so that its way counts for nothing.</summary>
    internal static bool IsBent(in CurveKey before, in CurveKey after) => before.Out is not null || after.In is not null;

    /// <summary>How the curve comes to a key or leaves it; none where there is no curve on that side.</summary>
    /// <param name="side">One of the two.</param>
    public static CurveTurn? TurnOf(this ValueCurve curve, int key, CurveSides side, IReadOnlyList<CurveWay> ways)
    {
        var (keys, isIn) = (curve.Keys, side == CurveSides.In);
        if (isIn ? key == 0 : key == keys.Count - 1) return null;
        if (curve.Steps) return CurveTurn.Steps;
        if ((isIn ? keys[key].In : keys[key].Out) is not null) return IsLevelled(curve, key, side, ways) ? CurveTurn.Smooth : CurveTurn.Free;
        var next = isIn ? key : key + 1;
        return !IsBent(keys[next - 1], keys[next]) && keys[next].Way is { } way && ways.Find(way) is not null ? CurveTurn.Way : CurveTurn.Straight;
    }

    /// <summary>There is no corner at a key: the curve leaves it as steep as it comes, and at an end it is level.</summary>
    private static bool IsLevelled(ValueCurve curve, int key, CurveSides side, IReadOnlyList<CurveWay> ways)
    {
        // As steep as the curve is from key to key, a hundredth of it is not seen.
        const double Seen = 0.01;
        var keys = curve.Keys;
        var (first, last) = (keys[Math.Max(key - 1, 0)], keys[Math.Min(key + 1, keys.Count - 1)]);
        var usual = (Math.Abs(keys[key].Value - first.Value) + Math.Abs(last.Value - keys[key].Value)) / (last.Time - first.Time);
        var (here, there) = (SlopeOf(keys, key, side, ways), SlopeOf(keys, key, CurveSides.Both ^ side, ways));
        // One that goes straight up is as steep only as another.
        if (!double.IsFinite(here) || !double.IsFinite(there)) return here == there;
        return Math.Abs(here - there) <= Seen * Math.Max(usual, Math.Max(Math.Abs(here), Math.Abs(there)));
    }

    /// <summary>How much a value grows in a second just beside a key; nought where no curve is.</summary>
    private static double SlopeOf(IReadOnlyList<CurveKey> keys, int key, CurveSides side, IReadOnlyList<CurveWay> ways)
    {
        var isIn = side == CurveSides.In;
        if (isIn ? key == 0 : key == keys.Count - 1) return 0;
        if ((isIn ? keys[key].In : keys[key].Out) is { } handle) return (double)handle.Value / handle.Time;
        var next = isIn ? key : key + 1;
        var (before, after) = (keys[next - 1], keys[next]);
        if (after.Time <= before.Time) return 0;
        var straight = ((double)after.Value - before.Value) / (after.Time - before.Time);
        return IsBent(before, after) || after.Way is null || ways.Find(after.Way) is not { } way ? straight : straight * SlopeOf(way, atEnd: isIn);
    }

    /// <summary>How steep a way is where it begins or ends, 1 being straight on.</summary>
    private static double SlopeOf(CurveWay way, bool atEnd)
    {
        const float Beside = 1 / 1024f;
        if (way.Share is not { } share) return 0;
        return atEnd ? (share(1) - share(1 - Beside)) / Beside : (share(Beside) - share(0)) / Beside;
    }

    // ---- Changing it

    /// <summary>What has to be changed for the curve to turn in a way at some of its keys.</summary>
    public static IReadOnlyList<CurveChange> Turn(this ValueCurve curve, IReadOnlyCollection<int> at, CurveSides sides, CurveTurn turn, IReadOnlyList<CurveWay> ways)
    {
        if (curve.ReadOnly || at.Count == 0) return [];
        if (turn == CurveTurn.Steps) return curve.Steps ? [] : [new CurveChange.SetSteps(curve.Id, true)];
        var keys = curve.Keys.ToArray();
        foreach (var key in at)
        {
            var (goesIn, goesOut) = (sides.HasFlag(CurveSides.In) && key > 0, sides.HasFlag(CurveSides.Out) && key < keys.Length - 1);
            switch (turn)
            {
                case CurveTurn.Straight:
                    if (goesIn) keys[key] = keys[key] with { In = null, Way = null };
                    if (goesOut) (keys[key], keys[key + 1]) = (keys[key] with { Out = null }, keys[key + 1] with { Way = null });
                    break;
                case CurveTurn.Free or CurveTurn.Smooth:
                    if (goesIn) Bend(keys, key - 1, ways);
                    if (goesOut) Bend(keys, key, ways);
                    if (turn == CurveTurn.Smooth) Smooth(curve.Keys, keys, key, goesIn, goesOut, ways);
                    break;
            }
        }
        return Between(curve, keys);
    }

    /// <summary>What has to be changed for the curve to come to some of its keys by a way that has a name, or to go on from them by it.</summary>
    /// <param name="way">The way's id; none for straight on.</param>
    public static IReadOnlyList<CurveChange> Go(this ValueCurve curve, IReadOnlyCollection<int> at, CurveSides sides, string? way)
    {
        if (curve.ReadOnly || at.Count == 0) return [];
        var keys = curve.Keys.ToArray();
        foreach (var key in at)
        {
            if (sides.HasFlag(CurveSides.In) && key > 0) Set(key);
            if (sides.HasFlag(CurveSides.Out) && key < keys.Length - 1) Set(key + 1);
        }
        return Between(curve, keys);

        void Set(int next) => (keys[next - 1], keys[next]) = (keys[next - 1] with { Out = null }, keys[next] with { In = null, Way = way });
    }

    /// <summary>What has to be changed for a curve to have a key at a time, where none is yet, and to go on as it did.</summary>
    public static IReadOnlyList<CurveChange> Added(this ValueCurve curve, float time, IReadOnlyList<CurveWay> ways)
    {
        var after = curve.KeyAfter(time);
        var key = new CurveKey(time, curve.ValueAt(time, ways));
        if (curve.Steps || after == 0 || after == curve.Keys.Count) return [new CurveChange.Add(curve.Id, key)];
        var keys = curve.Keys.ToArray();
        var isStraight = !IsBent(keys[after - 1], keys[after]) && (keys[after].Way is not { } name || ways.Find(name) is null);
        if (isStraight) return [new CurveChange.Add(curve.Id, key)];
        Bend(keys, after - 1, ways);
        var (before, next) = CurveBend.Between(keys[after - 1], keys[after]).SplitAt(time);
        return
        [
            new CurveChange.Set(curve.Id, after - 1, keys[after - 1] with { Out = Beside(before.First, before.From) }),
            new CurveChange.Set(curve.Id, after, keys[after] with { In = Beside(next.Second, next.To) }),
            new CurveChange.Add(curve.Id, new(time, next.From.Y) { In = Beside(before.Second, before.To), Out = Beside(next.First, next.From) }),
        ];

        static CurveHandle Beside(Vector2 place, Vector2 key) => new(place.X - key.X, place.Y - key.Y);
    }

    /// <summary>Gives the part after a key both of its handles, where they are as good as where the curve goes now.</summary>
    private static void Bend(CurveKey[] keys, int first, IReadOnlyList<CurveWay> ways)
    {
        var (before, after) = (keys[first], keys[first + 1]);
        var span = after.Time - before.Time;
        var away = before.Out ?? new(span * Third, (float)(SlopeOf(keys, first, CurveSides.Out, ways) * span * Third));
        var back = after.In ?? new(-span * Third, (float)(-SlopeOf(keys, first + 1, CurveSides.In, ways) * span * Third));
        (keys[first], keys[first + 1]) = (before with { Out = away }, after with { In = back, Way = null });
    }

    /// <summary>Lays the handles of a key in one line.</summary>
    /// <param name="before">The keys as they were, which say how steep it is.</param>
    private static void Smooth(IReadOnlyList<CurveKey> before, CurveKey[] keys, int key, bool goesIn, bool goesOut, IReadOnlyList<CurveWay> ways)
    {
        var slope = goesIn && goesOut ? SlopeThrough(before, key) : goesIn ? SlopeOf(before, key, CurveSides.Out, ways) : SlopeOf(before, key, CurveSides.In, ways);
        if (goesIn && keys[key].In is { } back) keys[key] = keys[key] with { In = Along(back) };
        if (goesOut && keys[key].Out is { } away) keys[key] = keys[key] with { Out = Along(away) };

        CurveHandle Along(CurveHandle handle) => double.IsFinite(slope) ? handle with { Value = (float)(slope * handle.Time) } : handle;
    }

    /// <summary>How steep a curve goes through a key that is smooth on both sides: as from the key before to that after, but never so steep that it would go beyond any of the three. At a
    /// peak it is level.</summary>
    private static double SlopeThrough(IReadOnlyList<CurveKey> keys, int key)
    {
        // Up to three times as steep as the straight line, a curve with handles at a third stays between its keys.
        const double Steepest = 3;
        var (before, here, after) = (keys[key - 1], keys[key], keys[key + 1]);
        var (comes, goes) = (((double)here.Value - before.Value) / (here.Time - before.Time), ((double)after.Value - here.Value) / (after.Time - here.Time));
        if (comes * goes <= 0) return 0;
        var most = Steepest * Math.Min(Math.Abs(comes), Math.Abs(goes));
        return Math.Clamp(((double)after.Value - before.Value) / (after.Time - before.Time), -most, most);
    }

    private static IReadOnlyList<CurveChange> Between(ValueCurve curve, CurveKey[] keys)
    {
        var changes = new List<CurveChange>();
        if (curve.Steps) changes.Add(new CurveChange.SetSteps(curve.Id, false));
        for (var key = 0; key < keys.Length; key++)
            if (keys[key] != curve.Keys[key]) changes.Add(new CurveChange.Set(curve.Id, key, keys[key]));
        return changes;
    }

    // ---- To be drawn

    /// <summary>The curve between two of its keys as bends.</summary>
    internal static void Pieces(this ValueCurve curve, int first, IReadOnlyList<CurveWay> ways, List<CurveBend> into)
    {
        const int PiecesOfWay = 32;
        var (before, after) = (curve.Keys[first], curve.Keys[first + 1]);
        var (from, to) = (new Vector2(before.Time, before.Value), new Vector2(after.Time, after.Value));
        if (curve.Steps)
        {
            Wait();
            return;
        }
        if (IsBent(before, after))
        {
            into.Add(CurveBend.Between(before, after));
            return;
        }
        if (after.Way is null || ways.Find(after.Way) is not { } way || before.Value == after.Value)
        {
            into.Add(CurveBend.Straight(from, to));
            return;
        }
        if (way.Share is not { } share)
        {
            Wait();
            return;
        }
        var last = from;
        for (var piece = 0; piece < PiecesOfWay; piece++)
        {
            var next = piece + 1 == PiecesOfWay ? to : On(piece + 1);
            into.Add(CurveBend.Through(last, On(piece + Third).Y, On(piece + 2 * Third).Y, next));
            last = next;
        }

        Vector2 On(float piece) => new(float.Lerp(from.X, to.X, piece / PiecesOfWay), from.Y + (to.Y - from.Y) * share(piece / PiecesOfWay));

        void Wait()
        {
            var corner = new Vector2(to.X, from.Y);
            into.Add(CurveBend.Straight(from, corner));
            if (from.Y != to.Y) into.Add(CurveBend.Straight(corner, to));
        }
    }
}
