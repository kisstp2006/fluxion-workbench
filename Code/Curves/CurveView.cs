// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

/// <summary>Shows curves, and has them changed by hand: keys are moved, added and taken away, and bent by their handles. The curves are those of an <see cref="ICurveHost"/>, which is asked to change them, once for
/// each thing that is dragged; what is in sight and what is picked is the view's own.
/// <code>
/// public override void Draw(PanelUi ui) => _curves.Draw(ui);
/// public override bool Handle(in PanelInput input) => _curves.Handle(input);
/// </code></summary>
/// <param name="time">What of the time is in sight; the lanes of keys beside it can have the same one.</param>
public sealed partial class CurveView(Shell shell, ICurveHost host, AxisSight time, AxisSight values) : IOwnDrawing, IDisposable
{
    /// <summary>The place that keys and acts of the pointer are for in a key map while curves have them, and what the ids of their commands begin with.</summary>
    public const string KeyPlace = "curve", Commands = "fluxion.curves.";
    /// <summary>The menus of what is right-clicked: whoever has a command for one says so in its row.</summary>
    public const string GroundMenu = Commands + "ground", KeyMenu = Commands + "key";
    private const string Words = "fluxion.curve.";

    private readonly CurveLines _lines = new();
    private readonly KeyMarks _marks = new();
    private CurvePicks _picked = CurvePicks.None;
    /// <summary>The curves of the host, and as they are shown: with what is in the hand.</summary>
    private ValueCurve[] _curves = [];
    private IReadOnlyList<ValueCurve> _shown = [];
    private bool _isOld = true;
    private TimeLook? _look;
    private PanelUi? _lastUi;
    /// <summary>The part of the window it is in.</summary>
    private Box _box;
    /// <summary>What is to be brought in sight, once its part of the window is known: the picked keys alone, and the time too.</summary>
    private (bool Picked, bool Time)? _wantsFrame, _framed;
    /// <summary>Where the picked keys are to be found after the step that was just done.</summary>
    private List<(string Curve, List<float> Times)>? _picksAfter;

    public ICurveHost Host => host;
    public AxisSight Time => time;
    public AxisSight Values => values;
    public TimeRuler Ruler { get; } = new(time);

    /// <summary>The ruler stands above the curves; not where one stands there already.</summary>
    public bool HasRuler { get; set; } = true;
    /// <summary>A small quiet one for a part of a list, as in an inspector: it shows the one key that is picked with its handles, and the curve from the key before to the key after. It is always whole in sight.</summary>
    public bool IsSmall { get; init; }
    /// <summary>What is dragged is drawn to whole frames, to other keys and to the time that is shown. With Ctrl held it is the other way about.</summary>
    public bool Snaps { get; set; } = true;

    public IReadOnlyCollection<CurvePick> Picked => _picked;
    /// <summary>Raised when other keys are picked.</summary>
    public event Action? PickedChanged;

    private string Say(string word) => shell.Words.Say(Words + word);
    private float RulerHeight => HasRuler && !IsSmall ? TimeRuler.Height : 0;

    // ---- Places, in units from the upper left of its part of the window

    private Vector2 OnPart(double seconds, double value) => new(time.PlaceOf(seconds), _box.Height - values.PlaceOf(value));
    private double ValueAt(float y) => values.At(_box.Height - y);
    /// <summary>The upper left of its part of the window.</summary>
    internal Vector2 Corner => new(_box.X, _box.Y);
    internal TimeLook? Look => _look;
    /// <summary>Where a key is in the window.</summary>
    public Vector2 InWindow(double seconds, double value) => Corner + OnPart(seconds, value);

    private ValueCurve? Find(string id)
    {
        foreach (var curve in _shown)
            if (curve.Id == id) return curve;
        return null;
    }

    private ValueCurve? CurveBefore(string id) => Array.Find(_curves, curve => curve.Id == id);

    // ---- What is picked

    public void Pick(IEnumerable<CurvePick> keys)
    {
        _picked = new(keys.GroupBy(static pick => pick.Curve, static pick => pick.Key).Where(group => CurveBefore(group.Key) is { } curve && group.All(key => key >= 0 && key < curve.Keys.Count)));
        HasPicked();
    }

    public void PickAll() => Pick(_curves.SelectMany(static curve => Enumerable.Range(0, curve.Keys.Count).Select(key => new CurvePick(curve.Id, key))));

    public void PickNone() => Pick([]);

    /// <summary>Picks the key of a curve that is at a time, and nothing else; nothing where none is there.</summary>
    public void PickAt(string curve, double seconds)
    {
        Follow();
        Pick(CurveBefore(curve) is { } found && KeyAt(found, seconds) is >= 0 and var key ? [new(curve, key)] : []);
    }

    private static int KeyAt(ValueCurve curve, double seconds)
    {
        var after = curve.KeyAfter(seconds + ValueCurve.SameTime);
        return after > 0 && Math.Abs(curve.Keys[after - 1].Time - seconds) <= ValueCurve.SameTime ? after - 1 : -1;
    }

    private void HasPicked()
    {
        _isOld = true;
        shell.Redraw();
        PickedChanged?.Invoke();
    }

    /// <summary>Takes over the curves as they are now, as drawing them does. The picked keys are found again by their times.</summary>
    public void Follow()
    {
        var now = host.Curves;
        if (_curves.AsSpan().SequenceEqual(now as ValueCurve[] ?? [.. now])) return;
        var picks = _picksAfter ?? PickedAfter([]);
        (_curves, _picksAfter, _isOld, _pointed) = ([.. now], null, true, default);
        // What is in the hand, or about to be, was measured on the curves as they were.
        if (IsPressed && _hand is Hand.None or Hand.Keys or Hand.Handle) PutBack();
        _shown = _curves;
        var picked = PicksAt(picks);
        if (_picked.IsAs(picked)) return;
        _picked = picked;
        PickedChanged?.Invoke();
    }

    /// <summary>The keys that are at some times on the curves as they are shown.</summary>
    private CurvePicks PicksAt(List<(string Curve, List<float> Times)> picks) =>
        new(picks.SelectMany(each => Find(each.Curve) is { } curve ? each.Times.Select(at => new CurvePick(each.Curve, KeyAt(curve, at))).Where(static pick => pick.Key >= 0) : []));

    /// <summary>Has the host do something, as one step.</summary>
    private void Do(IReadOnlyList<CurveChange> changes)
    {
        if (changes.Count == 0) return;
        // What is added is picked.
        var added = changes.OfType<CurveChange.Add>().Select(static add => (add.Curve, new List<float> { add.Key.Time })).ToList();
        _picksAfter = added.Count > 0 ? added : PickedAfter(changes);
        host.Do(changes);
        Follow();
        _picksAfter = null;
        shell.Redraw();
    }

    /// <summary>The times at which the picked keys are after a step.</summary>
    private List<(string Curve, List<float> Times)> PickedAfter(IReadOnlyList<CurveChange> changes)
    {
        // The times of all keys of those curves; none for one that is gone.
        var after = _picked.Curves.ToDictionary(static id => id, id => CurveBefore(id)!.Keys.Select(static key => key.Time).ToArray());
        foreach (var change in changes)
            if (!after.TryGetValue(change.Curve, out var times)) continue;
            else if (change is CurveChange.Set set) times[set.Key] = set.To.Time;
            else if (change is CurveChange.Remove remove) times[remove.Key] = float.NaN;
        return [.. after.Select(each => (each.Key, _picked.Of(each.Key).Select(key => each.Value[key]).Where(static at => !float.IsNaN(at)).ToList()))];
    }

    public void Dispose()
    {
        GiveUp();
        _lines.Dispose();
        _marks.Dispose();
    }
}
