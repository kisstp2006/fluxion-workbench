// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Platform;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

public sealed partial class CurveView
{
    private enum Hand { None, Keys, Handle, Box, Slide, Now }
    private enum CurvePart { Ground, Ruler, Key, Handle, Line }

    /// <param name="Key">The key; of a line the curve alone.</param>
    private readonly record struct Pointed(CurvePart Part, CurvePick Key = default, CurveSides Side = 0);

    private sealed record Press(Pointed On, MouseButton Button, Vector2 At, Mods Held, bool Slides);

    /// <summary>How far a button's press goes before it is a drag and no click, in units of the window.</summary>
    private const float DragStart = 4;

    private Pointed _pointed;
    private Hand _hand;
    private Press? _press;
    private Mods _held;
    /// <summary>The pointer from the upper left of its part of the window.</summary>
    private Vector2 _pointer;
    /// <summary>Where the button went down, on the curves: what is in sight can go on while something is in the hand.</summary>
    private Vector2 _boxFrom;
    private (double Seconds, double Value) _handFrom;
    /// <summary>The key that was taken, which all the others go along with, and whose handle it is.</summary>
    private CurvePick _lead;
    private CurveSides _side;
    /// <summary>What the step will be once it is let go of.</summary>
    private IReadOnlyList<CurveChange> _inHand = [];
    /// <summary>What it was drawn to, and the time and value that are told.</summary>
    private (double? Time, double? Value) _snapped;
    private Vector2? _told;

    private string? DoneBy(PointerAct act, Mods held) =>
        shell.Keys.Map.Find(new Chord(act, held), KeyPlace) is { } command && command.StartsWith(Commands, StringComparison.Ordinal) ? command[Commands.Length..] : null;

    /// <summary>A button went down here that has not come up yet: that is to be told here, wherever the pointer is by then and whatever is seen.</summary>
    public bool IsPressed => _press is not null;

    /// <summary>Lets go of the button that is held, for whoever shows the curves no more: what was dragged is where it was.</summary>
    public void GiveUp()
    {
        if (IsPressed) PutBack();
    }

    /// <summary>Told of all the pointer does, and of the key that puts back what is in the hand.</summary>
    /// <returns>Whether that was all it was for.</returns>
    public bool Handle(in PanelInput input)
    {
        if (_box.Width == 0 || _lastUi is null) return false;
        (_pointer, _held) = (input.Pointer - Corner, input.Held);
        switch (input.Kind)
        {
            case PanelInputKind.Moved when _press is { } press:
                if (_hand == Hand.None && Vector2.Distance(press.At, input.Pointer) >= DragStart) Seize(press);
                if (_hand != Hand.None) CarryOnce();
                return true;
            case PanelInputKind.Moved: return PointAt(IsOver ? PartAt(_pointer) : default);
            // The other button puts back what is in the hand.
            case PanelInputKind.Pressed when _press is not null:
                if (_hand is not (Hand.None or Hand.Slide or Hand.Now)) PutBack();
                return true;
            case PanelInputKind.Pressed when IsOver: return Down(input);
            case PanelInputKind.Released when _press?.Button == input.Button:
                Up();
                return true;
            // In a list that is scrolled, the wheel is for that.
            case PanelInputKind.Wheel when IsOver && !IsSmall:
                Roll(input);
                return true;
            case PanelInputKind.Key when input.Key == Key.Escape && _hand is not (Hand.None or Hand.Slide or Hand.Now):
                PutBack();
                return true;
            // What is held counts at once, and nothing else is done with the keys while something is in the hand or about to be.
            case PanelInputKind.Key or PanelInputKind.KeyUp when IsPressed && _hand is Hand.None or Hand.Keys or Hand.Handle:
                if (_hand != Hand.None) Carry();
                return true;
            default: return false;
        }
    }

    private bool IsOver => _pointer.X >= 0 && _pointer.Y >= 0 && _pointer.X < _box.Width && _pointer.Y < _box.Height;

    private bool PointAt(in Pointed now)
    {
        if (now == _pointed) return false;
        _pointed = now;
        return true;
    }

    private CursorShape? ShapeOfPointer() => _hand switch
    {
        Hand.Slide => CursorShape.ResizeAll,
        Hand.Now => CursorShape.ResizeEW,
        not Hand.None => null,
        _ => _pointed.Part switch
        {
            CurvePart.Ruler => CursorShape.ResizeEW,
            CurvePart.Key or CurvePart.Handle or CurvePart.Line => CursorShape.PointingHand,
            _ => null,
        },
    };

    // ---- What is where

    /// <summary>What is at a place, the uppermost first.</summary>
    private Pointed PartAt(Vector2 place)
    {
        const float NearKey = 9, NearHandle = 8, NearLine = 5;
        if (place.Y < RulerHeight) return new(CurvePart.Ruler);
        // A handle that lies in its key is not to be in the way of it.
        var (nearest, found) = (NearHandle, new Pointed(CurvePart.Ground));
        foreach (var (pick, curve, side, key, handle) in Handles)
            if (!curve.ReadOnly && Vector2.Distance(handle, place) is var far && far < nearest && Vector2.Distance(key, handle) > NearHandle / 2) (nearest, found) = (far, new(CurvePart.Handle, pick, side));
        if (found.Part == CurvePart.Handle) return found;
        nearest = NearKey;
        foreach (var curve in _shown)
        {
            if (IsSmall && _picked.Of(curve.Id).Length == 0) continue;
            for (var key = curve.KeyAfter(time.At(place.X - NearKey)); key < curve.Keys.Count && time.PlaceOf(curve.Keys[key].Time) <= place.X + NearKey; key++)
            {
                var pick = new CurvePick(curve.Id, key);
                var far = Vector2.Distance(OnPart(curve.Keys[key].Time, curve.Keys[key].Value), place);
                if (IsSmall && !_picked.Has(pick)) continue;
                // Of two at one place it is the picked one, else that drawn last.
                if (far < nearest || far == nearest && !_picked.Has(found.Key)) (nearest, found) = (far, new(CurvePart.Key, pick));
            }
        }
        if (found.Part == CurvePart.Key || IsSmall) return found;
        nearest = NearLine;
        foreach (var curve in _shown)
        {
            if (curve.Keys.Count == 0) continue;
            var before = OnLine(curve, place.X - NearLine);
            for (var beside = 1 - NearLine; beside <= NearLine; beside++)
            {
                var next = OnLine(curve, place.X + beside);
                if (ToLine(place, before, next) is var far && far < nearest) (nearest, found) = (far, new(CurvePart.Line, new(curve.Id, -1)));
                before = next;
            }
        }
        return found;

        Vector2 OnLine(ValueCurve curve, float x) => new(x, OnPart(0, curve.ValueAt(time.At(x), host.Ways)).Y);

        static float ToLine(Vector2 place, Vector2 from, Vector2 to)
        {
            var way = to - from;
            var share = Math.Clamp(Vector2.Dot(place - from, way) / MathF.Max(way.LengthSquared(), float.Epsilon), 0, 1);
            return Vector2.Distance(place, from + way * share);
        }
    }

    // ---- The wheel

    private void Roll(in PanelInput input)
    {
        const float SlideStep = 60;
        var (does, notches) = (_pointer.X < LabelsWidth && input.Held == 0 ? "taller" : DoneBy(PointerAct.Wheel, input.Held), input.Wheel.Y);
        if (input.Wheel.X != 0) time.Slide(input.Wheel.X * SlideStep);
        else if (does == "nearer") time.Zoom(notches, _pointer.X);
        else if (does == "taller") values.Zoom(notches, _box.Height - _pointer.Y);
        else if (does == "slide-across") time.Slide(-notches * SlideStep);
        else values.Slide(notches * SlideStep);
        PointAt(PartAt(_pointer));
        if (_hand != Hand.None) Carry();
    }

    // ---- A button goes down, and comes up where it went down

    /// <summary>The key was picked already when the button went down on it.</summary>
    private bool _pressedPicked;

    private bool Down(in PanelInput input)
    {
        if (input.Button is not (MouseButton.Left or MouseButton.Middle or MouseButton.Right)) return false;
        var on = PartAt(_pointer);
        PointAt(on);
        var act = input.Button switch { MouseButton.Left => PointerAct.LeftDrag, MouseButton.Right => PointerAct.RightDrag, _ => PointerAct.MiddleDrag };
        _press = new(on, input.Button, input.Pointer, input.Held, !IsSmall && DoneBy(act, input.Held) == "slide");
        (_boxFrom, _handFrom) = (_pointer, (time.At(_pointer.X), ValueAt(_pointer.Y)));
        if (input.Button != MouseButton.Left) return true;
        if (input.IsDouble && Twice(on))
        {
            _press = null;
            return true;
        }
        _pressedPicked = _picked.Has(on.Key);
        switch (on.Part)
        {
            case CurvePart.Ruler:
                _hand = Hand.Now;
                Carry();
                break;
            case CurvePart.Key when !_pressedPicked: Pick(input.Held.HasFlag(Mods.Shift) ? [.. _picked, on.Key] : [on.Key]); break;
        }
        return true;
    }

    /// <summary>Clicked twice: a key becomes smooth, and straight again; elsewhere a new one is made.</summary>
    private bool Twice(in Pointed on)
    {
        switch (on.Part)
        {
            case CurvePart.Key:
                Turn(CurveSides.Both, TurnOf(CurveSides.In) == CurveTurn.Smooth || TurnOf(CurveSides.Out) == CurveTurn.Smooth ? CurveTurn.Straight : CurveTurn.Smooth);
                return true;
            case CurvePart.Line when CurveBefore(on.Key.Curve) is { ReadOnly: false } curve && KeyAt(curve, Whole(_handFrom.Seconds)) < 0:
                Do(curve.Added((float)Whole(_handFrom.Seconds), host.Ways));
                return true;
            // On the ground it can only be meant for the one curve there is, and lies where the pointer is.
            case CurvePart.Ground when !IsSmall && _curves is [{ ReadOnly: false } only] && KeyAt(only, Whole(_handFrom.Seconds)) < 0:
                Do([new CurveChange.Add(only.Id, new((float)Whole(_handFrom.Seconds), (float)_handFrom.Value))]);
                return true;
            default: return false;
        }
    }

    /// <summary>The button came up. What was not dragged was clicked.</summary>
    private void Up()
    {
        if (_carriesLater) Carry();
        var (press, hand, changes) = (_press!, _hand, _inHand);
        if (hand == Hand.Box) PickBox();
        LetGo();
        if (hand is Hand.Keys or Hand.Handle)
        {
            host.InHand([]);
            Do(changes);
        }
        if (hand != Hand.None) return;
        var adds = press.Held.HasFlag(Mods.Shift);
        if (press.Button == MouseButton.Right)
        {
            // What is clicked is what the menu is about.
            if (press.On.Part == CurvePart.Key && !_picked.Has(press.On.Key)) Pick([press.On.Key]);
            else if (press.On.Part == CurvePart.Line) PickLine(press.On.Key.Curve, adds: false);
            _lastUi!.ShowMenu(MenuAt(press.On));
            return;
        }
        if (press.Button != MouseButton.Left || IsSmall) return;
        switch (press.On.Part)
        {
            case CurvePart.Ground when !adds && _picked.Count > 0: PickNone(); break;
            case CurvePart.Line: PickLine(press.On.Key.Curve, adds); break;
            // One of several that were picked: now it alone is, or with Shift it no longer.
            case CurvePart.Key when _pressedPicked:
                if (adds) Pick([.. _picked.Where(pick => pick != press.On.Key)]);
                else if (_picked.Count > 1) Pick([press.On.Key]);
                break;
        }
    }

    private void PickLine(string id, bool adds)
    {
        if (CurveBefore(id) is { } curve) Pick([.. adds ? _picked : CurvePicks.None, .. Enumerable.Range(0, curve.Keys.Count).Select(key => new CurvePick(id, key))]);
    }

    private void LetGo()
    {
        (_press, _hand, _inHand, _snapped, _told, _carriesLater) = (null, Hand.None, [], default, null, false);
        if (!ReferenceEquals(_shown, _curves)) (_shown, _isOld) = (_curves, true);
        PointAt(IsOver ? PartAt(_pointer) : default);
        shell.Redraw();
    }

    /// <summary>What was dragged is where it was, and nothing was done. The button that is still held does nothing more.</summary>
    private void PutBack()
    {
        var wasChanging = _hand is Hand.Keys or Hand.Handle;
        LetGo();
        if (wasChanging) host.InHand([]);
    }

    // ---- What is dragged

    /// <summary>A press has become a drag.</summary>
    private void Seize(Press press)
    {
        if (press.Slides)
        {
            _hand = Hand.Slide;
            return;
        }
        if (press.Button != MouseButton.Left) return;
        _lead = press.On.Key;
        switch (press.On.Part)
        {
            case CurvePart.Key when CurveBefore(_lead.Curve) is { ReadOnly: false }: _hand = Hand.Keys; break;
            case CurvePart.Handle:
                (_hand, _side) = (Hand.Handle, press.On.Side);
                // Both sides stay in one line where they were, as long as Alt does not part them.
                var curve = CurveBefore(_lead.Curve)!;
                _turnsBoth = curve.TurnOf(_lead.Key, _side, host.Ways) == CurveTurn.Smooth && (_side == CurveSides.In ? curve.Keys[_lead.Key].Out : curve.Keys[_lead.Key].In) is not null;
                break;
            case CurvePart.Ground or CurvePart.Line when !IsSmall: _hand = Hand.Box; break;
        }
    }
    private bool _turnsBoth;

    /// <summary>A mouse can tell of many moves between two frames. The first counts at once, and what comes after it when the next frame is drawn.</summary>
    private void CarryOnce()
    {
        if (_wasCarried) _carriesLater = true;
        else Carry();
        shell.Redraw();
    }
    private bool _wasCarried, _carriesLater;

    private void Carry()
    {
        (_wasCarried, _carriesLater) = (true, false);
        switch (_hand)
        {
            case Hand.Slide:
                time.From += _handFrom.Seconds - time.At(_pointer.X);
                values.From += _handFrom.Value - ValueAt(_pointer.Y);
                break;
            case Hand.Now: host.GoTo(Math.Clamp(Whole(time.At(_pointer.X)), host.Times.First, host.Times.Last)); break;
            case Hand.Keys: Hold(CarriedKeys()); break;
            case Hand.Handle: Hold(CarriedHandle()); break;
        }
        shell.Redraw();
    }

    /// <summary>Shows what the step would be, here and wherever the host shows it.</summary>
    private void Hold(IReadOnlyList<CurveChange> changes)
    {
        (_inHand, _shown, _isOld) = (changes, CurveChange.After(_curves, changes), true);
        _pickedInHand = AreInPlace(changes) ? _picked : PicksAt(PickedAfter(changes));
        host.InHand(changes);
    }

    /// <summary>Whether each key that is another now has the place among those that are shown that it had before: none went past another, and none is gone.</summary>
    private bool AreInPlace(IReadOnlyList<CurveChange> changes)
    {
        ValueCurve? curve = null;
        foreach (var change in changes)
        {
            if (change is not CurveChange.Set set) return false;
            if (curve?.Id != set.Curve) curve = Find(set.Curve)!;
            if (curve.Keys[set.Key] != set.To) return false;
        }
        return true;
    }

    /// <summary>The picked keys by their places among those that are shown: while some are dragged past others, these places change.</summary>
    private CurvePicks PickedNow => ReferenceEquals(_shown, _curves) ? _picked : _pickedInHand;
    private CurvePicks _pickedInHand = CurvePicks.None;

    private bool IsSnapping => Snaps != _held.HasFlag(Mods.Control);

    /// <summary>A time at the nearest whole frame, where there are frames and what is dragged is drawn to them.</summary>
    private double Whole(double seconds) => host.Rate > 0 && IsSnapping ? Math.Round(seconds * host.Rate) / host.Rate : seconds;

    private IReadOnlyList<CurveChange> CarriedKeys()
    {
        var lead = CurveBefore(_lead.Curve)!.Keys[_lead.Key];
        var (seconds, value) = (time.At(_pointer.X) - _handFrom.Seconds, ValueAt(_pointer.Y) - _handFrom.Value);
        _snapped = default;
        if (_held.HasFlag(Mods.Shift))
        {
            var (first, last) = PickedReach;
            if (last > first) return Stretched(lead, seconds, first, last);
            // One key goes either along or up.
            if (Math.Abs(seconds * time.Unit) >= Math.Abs(value * values.Unit)) value = 0;
            else seconds = 0;
        }
        if (seconds != 0) seconds = Drawn(lead.Time + seconds) - lead.Time;
        if (value != 0) value = DrawnValue(lead.Value + value) - lead.Value;
        return MovedBy(seconds, value);
    }

    /// <summary>The times of the first and the last of the picked keys.</summary>
    private (float First, float Last) PickedReach => (_picked.Curves.Min(id => CurveBefore(id)!.Keys[_picked.Of(id)[0]].Time), _picked.Curves.Max(id => CurveBefore(id)!.Keys[_picked.Of(id)[^1]].Time));

    /// <summary>The picked keys at other times and values, as far as they can go.</summary>
    private IReadOnlyList<CurveChange> MovedBy(double seconds, double value)
    {
        var ((least, most), (first, last)) = (host.Times, PickedReach);
        seconds = Math.Clamp(seconds, Math.Min(0, least - first), Math.Max(0, most - last));
        return Placed(key => key with { Time = (float)(key.Time + seconds), Value = (float)(key.Value + value) });
    }

    /// <summary>The picked keys farther from one another or nearer, about the one that is farthest from that in the hand, with their handles.</summary>
    private IReadOnlyList<CurveChange> Stretched(in CurveKey lead, double seconds, float first, float last)
    {
        const double Least = 0.01;
        var still = lead.Time - first >= last - lead.Time ? first : last;
        var wanted = Drawn(lead.Time + seconds);
        var times = Math.Max(Least, (wanted - still) / (lead.Time - still));
        // None of them goes to where no key can be.
        var (least, most) = host.Times;
        if (still == first) times = Math.Min(times, (most - (double)still) / (last - still));
        else times = Math.Min(times, ((double)still - least) / (still - first));
        return Placed(key => key with
        {
            Time = (float)(still + (key.Time - still) * times),
            In = key.In is { } back ? back with { Time = (float)(back.Time * times) } : null,
            Out = key.Out is { } away ? away with { Time = (float)(away.Time * times) } : null,
        });
    }

    /// <summary>The picked keys where they are taken to. In a small one they are the numbers of one vector: they stay at one time, and each has a value of its own.</summary>
    private IReadOnlyList<CurveChange> Placed(Func<CurveKey, CurveKey> place)
    {
        var changes = new List<CurveChange>();
        foreach (var (curve, keys) in Changeable)
        {
            var (from, taken) = (changes.Count, new List<float>());
            if (curve.Id == _lead.Curve && _picked.Has(_lead) && place(curve.Keys[_lead.Key]) is var led) _told = new(led.Time, led.Value);
            foreach (var key in keys)
            {
                var to = place(curve.Keys[key]);
                if (IsSmall && _hand == Hand.Keys && curve.Id != _lead.Curve) to = to with { Value = curve.Keys[key].Value };
                if (to == curve.Keys[key]) continue;
                changes.Add(new CurveChange.Set(curve.Id, key, to));
                taken.Add(to.Time);
            }
            if (changes.Count == from || keys.Length == curve.Keys.Count) continue;
            // A key that another is laid on is gone.
            foreach (var at in taken)
                if (KeyAt(curve, at) is >= 0 and var under && !_picked.Has(curve.Id, under) && new CurveChange.Remove(curve.Id, under) is var gone && !gone.Equals(changes[^1])) changes.Add(gone);
        }
        return changes;
    }

    private IReadOnlyList<CurveChange> CarriedHandle()
    {
        const float Level = 5;
        var curve = CurveBefore(_lead.Curve)!;
        var (key, isIn) = (curve.Keys[_lead.Key], _side == CurveSides.In);
        var (seconds, value) = (time.At(_pointer.X) - key.Time, ValueAt(_pointer.Y) - key.Value);
        // It stays on its side, and within the part of the curve that it pulls.
        seconds = isIn ? Math.Clamp(seconds, curve.Keys[_lead.Key - 1].Time - key.Time, 0) : Math.Clamp(seconds, 0, curve.Keys[_lead.Key + 1].Time - key.Time);
        _snapped = default;
        if (_held.HasFlag(Mods.Shift) && (isIn ? key.In : key.Out) is { } before && before.Time != 0) value = seconds * before.Value / before.Time;
        else if (IsSnapping && Math.Abs(value * values.Unit) <= Level) (value, _snapped) = (0, (null, key.Value));
        var handle = new CurveHandle((float)seconds, (float)value);
        _told = new((float)(key.Time + seconds), (float)(key.Value + value));
        var other = isIn ? key.Out : key.In;
        if (_turnsBoth && !_held.HasFlag(Mods.Alt) && other is { } beyond) other = Opposite(handle, beyond, isIn ? curve.Keys[_lead.Key + 1].Time - key.Time : key.Time - curve.Keys[_lead.Key - 1].Time);
        var to = isIn ? key with { In = handle, Out = other } : key with { Out = handle, In = other };
        return to == key ? [] : [new CurveChange.Set(curve.Id, _lead.Key, to)];
    }

    /// <summary>The other handle of a key turned into one line with that in the hand, as long as it was on the window.</summary>
    /// <param name="span">How far in time it can go.</param>
    private CurveHandle Opposite(CurveHandle hand, CurveHandle other, float span)
    {
        var (unit, value) = (time.Unit, values.Unit);
        var (length, was) = (double.Hypot(hand.Time * unit, hand.Value * value), double.Hypot(other.Time * unit, other.Value * value));
        if (length < 1) return other;
        var (seconds, rise) = (-hand.Time * was / length, -hand.Value * was / length);
        var fits = Math.Abs(seconds) > span ? span / Math.Abs(seconds) : 1;
        return new((float)(seconds * fits), (float)(rise * fits));
    }

    // ---- What is dragged is drawn to something near

    private const float Reach = 6;

    /// <summary>A time drawn to that of another key or to the time that is shown, where one is near, and else to a whole frame.</summary>
    private double Drawn(double seconds)
    {
        if (!IsSnapping) return seconds;
        var (nearest, found) = (Reach / time.Unit, default(double?));
        if (host.Now is { } now) Try(now);
        foreach (var curve in _curves)
            for (var key = curve.KeyAfter(seconds - nearest); key < curve.Keys.Count && curve.Keys[key].Time <= seconds + Reach / time.Unit; key++)
                if (!_picked.Has(curve.Id, key)) Try(curve.Keys[key].Time);
        if (found is null) return Whole(seconds);
        _snapped.Time = found;
        return found.Value;

        void Try(double at)
        {
            // A frame that is nearer than what is beside it wins, else no key could be put right next to another.
            if (Math.Abs(at - seconds) >= nearest || host.Rate > 0 && Math.Abs(at - seconds) > Math.Abs(Whole(seconds) - seconds) + ValueCurve.SameTime) return;
            (nearest, found) = (Math.Abs(at - seconds), at);
        }
    }

    /// <summary>A value drawn to that of another key in sight or to a line of values, where one is near.</summary>
    private double DrawnValue(double value)
    {
        if (!IsSnapping) return value;
        var step = ValueStep;
        var (nearest, found) = (Reach / values.Unit, default(double?));
        if (!IsSmall) Try(Math.Round(value / step) * step);
        foreach (var curve in _curves)
            for (var key = curve.KeyAfter(time.From); key < curve.Keys.Count && curve.Keys[key].Time <= time.At(_box.Width); key++)
                if (!_picked.Has(curve.Id, key)) Try(curve.Keys[key].Value);
        _snapped.Value = found;
        return found ?? value;

        void Try(double at)
        {
            if (Math.Abs(at - value) < nearest) (nearest, found) = (Math.Abs(at - value), at);
        }
    }

    private void PickBox()
    {
        var (least, most) = (Vector2.Min(_boxFrom, _pointer), Vector2.Max(_boxFrom, _pointer));
        var inside = new List<CurvePick>();
        foreach (var curve in _curves)
            for (var key = curve.KeyAfter(time.At(least.X)); key < curve.Keys.Count && time.PlaceOf(curve.Keys[key].Time) <= most.X; key++)
                if (OnPart(0, curve.Keys[key].Value).Y is var y && y >= least.Y && y <= most.Y) inside.Add(new(curve.Id, key));
        if (_held.HasFlag(Mods.Alt)) Pick([.. _picked.Except(inside)]);
        else if (_held.HasFlag(Mods.Shift)) Pick([.. _picked, .. inside]);
        else Pick(inside);
    }

    // ---- The view goes on while something is dragged to its edge

    private double _wentOnAt;

    private void GoOnAtEdge(PanelUi ui)
    {
        const float Edge = 20, Speed = 700;
        const double LongestStep = 0.05;
        if (_hand is not (Hand.Keys or Hand.Box) || IsSmall) return;
        float Beyond(float place, float room) => Math.Clamp(place < Edge ? (place - Edge) / Edge : place > room - Edge ? (place - room + Edge) / Edge : 0, -1, 1);
        var way = new Vector2(Beyond(_pointer.X, _box.Width), Beyond(_pointer.Y - RulerHeight, _box.Height - RulerHeight));
        var by = way * Speed * (float)Math.Min(LongestStep, ui.Now - _wentOnAt);
        _wentOnAt = ui.Now;
        if (way == Vector2.Zero) return;
        var from = (time.From, values.From);
        time.Slide(by.X);
        values.Slide(-by.Y);
        // The corner that a box began at stays on the curves.
        _boxFrom = OnPart(_handFrom.Seconds, _handFrom.Value);
        Carry();
        if (from != (time.From, values.From)) ui.Wake(0);
    }
}
