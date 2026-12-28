// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Curves;

/// <summary>What pulls a curve to it beside a key, counted from the key itself.</summary>
/// <param name="Time">Seconds: below nought for the curve that comes in.</param>
public readonly record struct CurveHandle(float Time, float Value);

/// <summary>A value of a curve at a time, and how it is got to and left.</summary>
/// <param name="Time">Seconds.</param>
public readonly record struct CurveKey(float Time, float Value)
{
    /// <summary>The <see cref="CurveWay"/> by which it is got to from the key before, where neither has a handle on that side; none for straight on.</summary>
    public string? Way { get; init; }
    /// <summary>The handle of the curve that comes in.</summary>
    public CurveHandle? In { get; init; }
    /// <summary>The handle of the curve that goes out.</summary>
    public CurveHandle? Out { get; init; }
}

/// <summary>A way from one key to the next that has a name, as "quad_in".</summary>
/// <param name="Share">How much of the way is done once so much of the time is over, both from 0 to 1; none for one that waits until the time is over.</param>
public sealed record CurveWay(string Id, string Title, Func<float, float>? Share)
{
    /// <summary>What it stands under in a menu together with others; nothing for one that stands by itself.</summary>
    public string Group { get; init; } = "";
}

/// <summary>A value that changes along a line, by its keys.</summary>
/// <param name="Id">What it is known by among those of its host.</param>
/// <param name="Keys">In the order of their times.</param>
public sealed record ValueCurve(string Id, string Title, Color Color, IReadOnlyList<CurveKey> Keys)
{
    /// <summary>Two keys closer together than this are at one time.</summary>
    public const float SameTime = 0.0005f;

    /// <summary>Each value is held until the next key.</summary>
    public bool Steps { get; init; }
    /// <summary>It is shown, and nothing of it can be changed.</summary>
    public bool ReadOnly { get; init; }
    /// <summary>What it is measured in, as "m".</summary>
    public string? Unit { get; init; }
}

/// <summary>Something that is to become of a curve. The places of keys are those before the step that it is a part of.</summary>
public abstract record CurveChange(string Curve)
{
    /// <summary>A key is another now: moved, or bent in another way.</summary>
    public sealed record Set(string Curve, int Key, CurveKey To) : CurveChange(Curve);
    public sealed record Add(string Curve, CurveKey Key) : CurveChange(Curve);
    public sealed record Remove(string Curve, int Key) : CurveChange(Curve);
    /// <summary>Whether the curve holds each value until the next key.</summary>
    public sealed record SetSteps(string Curve, bool Steps) : CurveChange(Curve);

    /// <summary>The curves as they are after a step, with their keys in order.</summary>
    public static IReadOnlyList<ValueCurve> After(IReadOnlyList<ValueCurve> curves, IReadOnlyList<CurveChange> changes)
    {
        if (changes.Count == 0) return curves;
        var after = curves.ToArray();
        foreach (var ofCurve in changes.GroupBy(static change => change.Curve))
        {
            var place = Array.FindIndex(after, curve => curve.Id == ofCurve.Key);
            if (place < 0) continue;
            var curve = after[place];
            var (keys, gone, steps) = (new List<CurveKey>(curve.Keys), new HashSet<int>(), curve.Steps);
            foreach (var change in ofCurve)
                switch (change)
                {
                    case Set set: keys[set.Key] = set.To; break;
                    case Add add: keys.Add(add.Key); break;
                    case Remove remove: gone.Add(remove.Key); break;
                    case SetSteps set: steps = set.Steps; break;
                }
            CurveKey[] left = gone.Count == 0 ? [.. keys] : [.. keys.Where((_, key) => !gone.Contains(key))];
            // The order of those at one time stays.
            after[place] = curve with { Steps = steps, Keys = AreInOrder(left) ? left : [.. left.OrderBy(static key => key.Time)] };
        }
        return after;
    }

    private static bool AreInOrder(CurveKey[] keys)
    {
        for (var key = 1; key < keys.Length; key++)
            if (keys[key].Time < keys[key - 1].Time) return false;
        return true;
    }
}

/// <summary>Has the curves that a <see cref="CurveView"/> shows, and does what is asked of them.</summary>
public interface ICurveHost
{
    /// <summary>In the order they are drawn. A curve that is another now is another object.</summary>
    IReadOnlyList<ValueCurve> Curves { get; }
    /// <summary>The ways that have a name, for the menu of a key.</summary>
    IReadOnlyList<CurveWay> Ways => [];
    /// <summary>The frames of a second, which keys are drawn to and times are told in; 0 for none.</summary>
    float Rate => 0;
    /// <summary>The seconds between which keys can be.</summary>
    (float First, float Last) Times => (0, float.MaxValue);
    /// <summary>The time that is shown elsewhere, where a line stands; none for no line.</summary>
    double? Now => null;

    /// <summary>The ruler was pressed: that time is to be shown.</summary>
    void GoTo(double seconds) { }

    /// <summary>Changes the curves, as one step for undo.</summary>
    void Do(IReadOnlyList<CurveChange> changes);

    /// <summary>Told what the step would be while something is dragged, so that it is seen elsewhere too, and an empty one once nothing is in the hand any more. Nothing is to be
    /// changed by it.</summary>
    void InHand(IReadOnlyList<CurveChange> changes) { }
}
