// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Workbench.Curves;

/// <summary>What of an axis is in sight, as the seconds of a timeline or the values of a curve: from where on, and how near. Two views that share one go together, as the keys of a timeline and its
/// curves. It is the user's own and stands in no file.</summary>
/// <param name="unit">How many units of the window one second or one of a value takes up at first.</param>
/// <param name="farthest">The least and the most of that.</param>
public sealed class AxisSight(double unit, double farthest, double nearest)
{
    /// <summary>What is before the start can be drawn in by so many units, so that a key that lies on it can be taken.</summary>
    private const double BeforeStart = 24;

    private double _from;
    private double? _start;

    /// <summary>What is at the left end of the window's part, or at its lower end.</summary>
    public double From
    {
        get => _from;
        set => _from = _start is { } start ? Math.Max(value, start - BeforeStart / Unit) : value;
    }

    /// <summary>How many units of the window one second or one of a value takes up.</summary>
    public double Unit { get; private set; } = unit;

    /// <summary>Nothing lies before it; none where the axis goes on without end on that side too.</summary>
    public double? Start
    {
        get => _start;
        set => (_start, From) = (value, _from);
    }

    /// <summary>It was shown before; else all there is is brought in sight.</summary>
    public bool IsKnown { get; set; }

    /// <summary>That of a line of time, from a day in one glance to a thousandth of a second.</summary>
    public static AxisSight OfTime() => new(88, 0.005, 40000) { Start = 0 };

    /// <summary>That of values of any size.</summary>
    public static AxisSight OfValues() => new(100, 1e-9, 1e9);

    /// <summary>How far from the end something is, in units of the window.</summary>
    public float PlaceOf(double at) => (float)((at - From) * Unit);

    /// <summary>What is so far from the end.</summary>
    public double At(float place) => From + place / Unit;

    /// <summary>Goes nearer or farther, with what is at one place kept there.</summary>
    /// <param name="notches">Of a wheel; above nought for nearer.</param>
    /// <param name="about">That place, in units of the window from the end.</param>
    public bool Zoom(float notches, float about)
    {
        const double Notch = 1.2;
        var (kept, wanted) = (At(about), Math.Clamp(Unit * Math.Pow(Notch, notches), farthest, nearest));
        if (wanted == Unit) return false;
        Unit = wanted;
        From = kept - about / Unit;
        return true;
    }

    /// <summary>Slides what is in sight by units of the window: above nought to what is later or higher.</summary>
    public void Slide(float by) => From += by / Unit;

    /// <summary>Brings a stretch in sight as near as it can be seen whole.</summary>
    /// <param name="room">Of the window, in its units.</param>
    /// <param name="beside">What is left free of that at each end.</param>
    /// <param name="usual">How long a stretch without length is taken to be.</param>
    public void Frame(double least, double most, float room, float beside, double usual)
    {
        const double Alike = 1e-9;
        if (most - least <= Alike * Math.Max(1, Math.Abs(least))) (least, most) = (least - usual / 2, least + usual / 2);
        IsKnown = true;
        Unit = Math.Clamp(Math.Max(room - 2 * beside, 1) / (most - least), farthest, nearest);
        From = (least + most) / 2 - room / 2 / Unit;
    }

    /// <summary>Slides so that something is in sight, where it is not.</summary>
    public void Show(double at, float room, float beside)
    {
        var place = PlaceOf(at);
        if (place < beside) Slide(place - beside);
        else if (place > room - beside) Slide(place - room + beside);
    }

    // ---- As a text, to be kept

    private sealed record Kept(double From, double Unit);

    public override string ToString() => JsonSerializer.Serialize(new Kept(From, Unit));

    /// <summary>Takes over one that was kept. A text that is none changes nothing.</summary>
    public void Take(string? text)
    {
        if (text is null) return;
        try
        {
            if (JsonSerializer.Deserialize<Kept>(text) is not { Unit: > 0 } kept || !double.IsFinite(kept.From) || !double.IsFinite(kept.Unit)) return;
            (Unit, IsKnown) = (Math.Clamp(kept.Unit, farthest, nearest), true);
            From = kept.From;
        }
        catch (JsonException) { }
    }
}
