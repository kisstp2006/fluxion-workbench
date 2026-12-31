// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

public sealed partial class CurveView
{
    private const float LineWidth = 2, KeySize = 10, SmallKeySize = 14, HandleSize = 8, LabelSize = 10, LabelsWidth = 44;
    /// <summary>What is left free round the curves when they are brought in sight.</summary>
    private const float Beside = 28, SmallBeside = 18;
    private const float Fainter = 0.45f;

    /// <summary>Draws the curves over all of the open part, or over so much of it.</summary>
    /// <param name="id">What it is known by among the parts of its panel.</param>
    public void Draw(PanelUi ui, string id = "curves", float width = 0, float height = 0)
    {
        _lastUi = ui;
        if (_look?.Shades != ui.Shades) (_look, _isOld) = (new(ui.Shades), true);
        Follow();
        if (_carriesLater) Carry();
        _wasCarried = false;
        using (ui.Own(id, this, width, height))
        {
            if (ui.BoxOf(id) is { } box) TakeRoom(box, ui);
            GoOnAtEdge(ui);
        }
        if (_press is null && !ui.IsPointerWithin(id)) _pointed = default;
        ui.PointerShape ??= ShapeOfPointer();
    }

    private void TakeRoom(Box box, PanelUi ui)
    {
        var isOther = box.Width != _box.Width || box.Height != _box.Height;
        _box = box;
        if (IsSmall)
        {
            // It is always whole in sight, but stands still under a hand.
            if (_hand != Hand.None) return;
            var (from, unit, value, one) = (time.From, time.Unit, values.From, values.Unit);
            FrameSmall();
            if (isOther || (from, unit, value, one) != (time.From, time.Unit, values.From, values.Unit)) ui.Again();
            return;
        }
        // The time may be that of the lanes beside it, which is not to jump because curves are shown.
        if (!values.IsKnown && _curves.Length > 0) _wantsFrame ??= (false, !time.IsKnown);
        // It was framed in the room that it had before it was laid out here.
        if (isOther && _framed is { } before) _wantsFrame ??= before;
        _framed = _wantsFrame;
        if (_wantsFrame is not { } wanted) return;
        _wantsFrame = null;
        FrameAll(wanted.Picked, wanted.Time);
        ui.Again();
    }

    private void FrameAll(bool picked, bool withTime)
    {
        var (first, last, least, most) = (double.MaxValue, double.MinValue, double.MaxValue, double.MinValue);
        foreach (var curve in _shown)
            for (var key = 0; key < curve.Keys.Count; key++)
            {
                if (picked && !_picked.Has(curve.Id, key)) continue;
                Take(curve.Keys[key].Time, curve.Keys[key].Value);
                // Its handles are to be in sight once it is picked.
                foreach (var side in Sides)
                    if (HandleAt(curve, key, side) is { } handle) Take(handle.X, handle.Y);
                // The curve can go beyond its keys.
                if (key + 1 < curve.Keys.Count && (!picked || _picked.Has(curve.Id, key + 1))) TakeReach(curve, key);
            }
        if (first > last) (first, last, least, most) = (0, 1, 0, 1);
        if (withTime) time.Frame(first, last, _box.Width, Beside, 1);
        values.Frame(least, most, _box.Height - RulerHeight, Beside, Math.Max(1, Math.Abs(least)));

        void Take(double seconds, double value) => (first, last, least, most) = (Math.Min(first, seconds), Math.Max(last, seconds), Math.Min(least, value), Math.Max(most, value));

        void TakeReach(ValueCurve curve, int key)
        {
            _pieces.Clear();
            curve.Pieces(key, host.Ways, _pieces);
            foreach (var piece in _pieces)
            {
                var (low, high) = piece.Reach;
                (least, most) = (Math.Min(least, low), Math.Max(most, high));
            }
        }
    }
    private readonly List<CurveBend> _pieces = [];

    /// <summary>Brings the picked key in sight with its handles and the curve on both of its sides: of a vector those of all its numbers.</summary>
    private void FrameSmall()
    {
        var (first, last, least, most) = (double.PositiveInfinity, double.NegativeInfinity, double.PositiveInfinity, double.NegativeInfinity);
        foreach (var pick in _picked)
        {
            if (Find(pick.Curve) is not { } curve) continue;
            var (at, before, after) = (pick.Key, Math.Max(pick.Key - 1, 0), Math.Min(pick.Key + 1, curve.Keys.Count - 1));
            (first, last) = (Math.Min(first, curve.Keys[before].Time), Math.Max(last, curve.Keys[after].Time));
            for (var key = before; key <= after; key++) Take(curve.Keys[key].Value);
            _pieces.Clear();
            for (var part = before; part < after; part++) curve.Pieces(part, host.Ways, _pieces);
            foreach (var piece in _pieces)
            {
                var (low, high) = piece.Reach;
                Take(low);
                Take(high);
            }
            foreach (var side in Sides)
                if (HandleAt(curve, at, side) is { } handle) Take(handle.Y);
        }
        if (first > last) return;
        time.Frame(first, last, _box.Width, SmallBeside, 1);
        values.Frame(least, most, _box.Height, SmallBeside, Math.Max(1, Math.Abs(least)));

        void Take(double value) => (least, most) = (Math.Min(least, value), Math.Max(most, value));
    }

    // ---- The drawing

    void IOwnDrawing.Draw(OwnPass pass)
    {
        // The window may have been made larger or smaller after the last frame.
        if (_look is not { } look || _box.Width == 0) return;
        var all = new Box { Width = pass.Size.X, Height = pass.Size.Y };
        pass.Fill(all, IsSmall ? look.Shades.Well : look.Ground, IsSmall ? look.Shades.SmallRound : 0);
        if (!IsSmall)
        {
            Ruler.Rate = host.Rate;
            DrawValueLines(pass, look);
            Ruler.DrawLines(pass, all, look);
        }
        Tell(look);
        var top = ValueAt(0);
        if (_lines.Count > 0)
        {
            _lines.See(time, values, top);
            pass.Shade(_lines);
        }
        if (!IsSmall) DrawEnds(pass);
        DrawSnapped(pass, look);
        DrawHandleLines(pass, look);
        if (_marks.Count > 0)
        {
            DrawPointed(pass);
            _marks.See(time, values, top);
            pass.Shade(_marks);
        }
        DrawHandles(pass, look);
        if (_hand == Hand.Box)
        {
            var (least, most) = (Vector2.Min(_boxFrom, _pointer), Vector2.Max(_boxFrom, _pointer));
            var box = new Box { X = least.X, Y = least.Y, Width = most.X - least.X, Height = most.Y - least.Y };
            const float BoxTint = 0.12f;
            pass.Fill(box, look.Picked.WithAlpha(BoxTint));
            pass.Edge(box, look.Picked);
        }
        if (IsSmall) return;
        if (HasRuler) Ruler.Draw(pass, all with { Height = TimeRuler.Height }, look);
        if (host.Now is { } now) Ruler.DrawNow(pass, all, now, look, HasRuler);
        DrawTold(pass, look);
    }

    /// <summary>Tells the graphics card which curves and keys there are, where any of them is another than before.</summary>
    private void Tell(TimeLook look)
    {
        if (!_isOld) return;
        _isOld = false;
        var picked = PickedNow;
        _lines.Clear();
        _marks.Clear();
        (_lines.Width, _marks.Size) = (LineWidth, IsSmall ? SmallKeySize : KeySize);
        foreach (var curve in _shown)
        {
            var color = curve.ReadOnly ? curve.Color.WithAlpha(curve.Color.A * Fainter) : curve.Color;
            _pieces.Clear();
            for (var key = 0; key < curve.Keys.Count - 1; key++)
                if (!IsSmall || picked.Has(curve.Id, key) || picked.Has(curve.Id, key + 1)) curve.Pieces(key, host.Ways, _pieces);
            foreach (var piece in _pieces) _lines.Add(piece, color);
            if (IsSmall) continue;
            for (var key = 0; key < curve.Keys.Count; key++)
                if (!picked.Has(curve.Id, key)) Mark(curve, key, color);
        }
        // The picked ones lie over the others.
        foreach (var curve in _shown)
            foreach (var key in picked.Of(curve.Id)) Mark(curve, key, look.Picked);

        void Mark(ValueCurve curve, int key, Color color) => _marks.Add(curve.Keys[key].Time, curve.Keys[key].Value, color, curve.Steps ? KeyShape.Step : KeyShape.Usual);
    }

    /// <summary>What is between two lines of values that have a number.</summary>
    private double ValueStep
    {
        get
        {
            const double LeastApart = 36, Ten = 10, Half = 5, Fifth = 2;
            var least = LeastApart / values.Unit;
            var power = Math.Pow(Ten, Math.Floor(Math.Log10(least)));
            return least <= power ? power : least <= Fifth * power ? Fifth * power : least <= Half * power ? Half * power : Ten * power;
        }
    }

    private void DrawValueLines(OwnPass pass, TimeLook look)
    {
        const float AboveLine = 7, FromLeft = 4;
        const int MostPlaces = 6;
        const double Rounding = 1e-9;
        var step = ValueStep;
        var places = Math.Clamp((int)-Math.Floor(Math.Log10(step) + Rounding), 0, MostPlaces);
        var unit = _curves.Length > 0 && _curves[0].Unit is { } said && Array.TrueForAll(_curves, curve => curve.Unit == said) ? said : null;
        for (var line = Math.Ceiling(ValueAt(pass.Size.Y) / step); line * step <= ValueAt(RulerHeight); line++)
        {
            var y = OnPart(0, line * step).Y;
            pass.Line(new(0, y), new(pass.Size.X, y), 1 / pass.Scale, line == 0 ? look.Joins : look.Line);
            var words = _lastUi!.Written(line * step, places);
            pass.Say(unit is null ? words : $"{words} {unit}", FromLeft, y - AboveLine, look.Shades.Quiet, LabelSize);
        }
    }

    /// <summary>The first value goes on to the left and the last to the right, fainter than the curve.</summary>
    private void DrawEnds(OwnPass pass)
    {
        foreach (var curve in _shown)
        {
            if (curve.Keys.Count == 0) continue;
            var (first, last, color) = (OnPart(curve.Keys[0].Time, curve.Keys[0].Value), OnPart(curve.Keys[^1].Time, curve.Keys[^1].Value), curve.Color.WithAlpha(curve.Color.A * Fainter));
            if (first.X > 0) pass.Line(first with { X = 0 }, first with { X = MathF.Min(first.X, pass.Size.X) }, 1, color);
            if (last.X < pass.Size.X) pass.Line(last with { X = MathF.Max(last.X, 0) }, last with { X = pass.Size.X }, 1, color);
        }
    }

    private static readonly CurveSides[] Sides = [CurveSides.In, CurveSides.Out];

    /// <summary>Where a handle of a key lies as the curve is played, in seconds and value; none where the key has none on that side.</summary>
    private static Vector2? HandleAt(ValueCurve curve, int key, CurveSides side)
    {
        if (curve.Steps) return null;
        if (side == CurveSides.In) return key > 0 && curve.Keys[key].In is not null ? CurveBend.Between(curve.Keys[key - 1], curve.Keys[key]).Second : null;
        return key < curve.Keys.Count - 1 && curve.Keys[key].Out is not null ? CurveBend.Between(curve.Keys[key], curve.Keys[key + 1]).First : null;
    }

    /// <summary>The handles that are shown: those of the picked keys, as long as these are few.</summary>
    private IEnumerable<(CurvePick Pick, ValueCurve Curve, CurveSides Side, Vector2 Key, Vector2 Handle)> Handles
    {
        get
        {
            const int Most = 200;
            if (PickedNow.Count > Most) yield break;
            foreach (var pick in PickedNow)
            {
                if (Find(pick.Curve) is not { } curve || pick.Key >= curve.Keys.Count) continue;
                foreach (var side in Sides)
                    if (HandleAt(curve, pick.Key, side) is { } at) yield return (pick, curve, side, OnPart(curve.Keys[pick.Key].Time, curve.Keys[pick.Key].Value), OnPart(at.X, at.Y));
            }
        }
    }

    private void DrawHandleLines(OwnPass pass, TimeLook look)
    {
        foreach (var (_, _, _, key, handle) in Handles) pass.Line(key, handle, 1, look.Picked);
    }

    private void DrawHandles(OwnPass pass, TimeLook look)
    {
        const float Larger = 3;
        foreach (var (pick, _, side, _, handle) in Handles)
        {
            var size = HandleSize + (_pointed.Part == CurvePart.Handle && _pointed.Key == pick && _pointed.Side == side ? Larger : 0);
            pass.Fill(new Box { X = handle.X - size / 2, Y = handle.Y - size / 2, Width = size, Height = size }, look.Picked, size / 2);
        }
    }

    /// <summary>A ground under the key that the pointer is at.</summary>
    private void DrawPointed(OwnPass pass)
    {
        const float Larger = 8;
        if (_hand != Hand.None || _pointed.Part != CurvePart.Key || Find(_pointed.Key.Curve) is not { } curve || _pointed.Key.Key >= curve.Keys.Count) return;
        var key = curve.Keys[_pointed.Key.Key];
        pass.Diamond(OnPart(key.Time, key.Value), _marks.Size + Larger, curve.Color.WithAlpha(Fainter));
    }

    /// <summary>The lines that what is in the hand was drawn to.</summary>
    private void DrawSnapped(OwnPass pass, TimeLook look)
    {
        if (_snapped.Time is { } seconds) pass.Line(new(time.PlaceOf(seconds), 0), new(time.PlaceOf(seconds), pass.Size.Y), 1, look.Picked.WithAlpha(Fainter));
        if (_snapped.Value is { } value) pass.Line(new(0, OnPart(0, value).Y), new(pass.Size.X, OnPart(0, value).Y), 1, look.Picked.WithAlpha(Fainter));
    }

    /// <summary>The time and the value of what is in the hand, beside it.</summary>
    private void DrawTold(OwnPass pass, TimeLook look)
    {
        const float Size = 11, Height = 20, Inset = 7, Away = 14, Round = 4;
        if (_hand is not (Hand.Keys or Hand.Handle) || Find(_lead.Curve) is not { } curve || _told is not { } told) return;
        var words = $"{TimeText.Of(told.X, host.Rate)}   {_lastUi!.Written(told.Y)}{(curve.Unit is { } unit ? " " + unit : "")}";
        var (place, width) = (OnPart(told.X, told.Y) + new Vector2(Away, -Away - Height), pass.WidthOf(words, Size) + 2 * Inset);
        var box = new Box { X = Math.Clamp(place.X, 0, MathF.Max(0, pass.Size.X - width)), Y = MathF.Max(place.Y, RulerHeight), Width = width, Height = Height };
        pass.Fill(box, look.Shades.Plate, Round);
        pass.Say(words, box.X + Inset, box.Y + Height / 2, look.Shades.Text, Size);
    }
}
