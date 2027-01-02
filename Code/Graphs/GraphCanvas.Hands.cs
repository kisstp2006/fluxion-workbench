// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Platform;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

public sealed partial class GraphCanvas
{
    private enum Hand { None, Nodes, GroupSize, Box, Wire, CutLine, Slide, Number, Map }

    /// <summary>What the pointer does while a button is held that went down on the sheet.</summary>
    private Hand _hand;
    /// <summary>Where the button went down on the sheet.</summary>
    private Vector2 _handFrom;
    private Press? _press;
    private Mods _held;
    /// <summary>The pointer in the window.</summary>
    private Vector2 _inWindow;

    /// <param name="Drags">What the key map says a drag with this button does, as "slide"; null for what is dragged by itself.</param>
    private sealed record Press(Pointed On, MouseButton Button, Vector2 InWindow, Mods Held, string? Drags);

    /// <summary>What an act of the pointer does here, by the key map: the last part of a command's id.</summary>
    private string? DoneBy(PointerAct act, Mods held) =>
        shell.Keys.Map.Find(new Chord(act, held), KeyPlace) is { } command && command.StartsWith(Commands, StringComparison.Ordinal) ? command[Commands.Length..] : null;

    /// <summary>How far a button's press goes before it is a drag and no click, in units of the window.</summary>
    private const float DragStart = 4;

    /// <summary>Told of all the pointer does, and of the key that puts back what is in the hand.</summary>
    /// <returns>Whether that was all it was for.</returns>
    public bool Handle(in PanelInput input)
    {
        if (_box.Width == 0 || _lastUi is null) return false;
        (_inWindow, _held, _pointer) = (input.Pointer, input.Held, PlaceAt(input.Pointer));
        if (!_lastUi.IsMenuOpen) _menuAt = null;
        switch (input.Kind)
        {
            case PanelInputKind.Moved when _press is { } press:
                if (_hand == Hand.None && Vector2.Distance(press.InWindow, input.Pointer) >= DragStart) Seize(press);
                if (_hand != Hand.None) Carry();
                return true;
            case PanelInputKind.Moved: return PointAt(IsOverSheet ? PartAt(_pointer) : default);
            // The other button puts back what is in the hand.
            case PanelInputKind.Pressed when _press is not null:
                if (_hand is not (Hand.None or Hand.Slide)) PutBack();
                return true;
            case PanelInputKind.Pressed when IsOverSheet: return Down(input);
            case PanelInputKind.Released when _press?.Button == input.Button:
                Up();
                return true;
            case PanelInputKind.Wheel when IsOverSheet:
                Roll(input);
                return true;
            case PanelInputKind.Key when input.Key == Key.Escape && _hand != Hand.None:
                PutBack();
                return true;
            default: return false;
        }
    }

    /// <summary>The pointer is over the sheet, and not over a field or a button that floats on it.</summary>
    private bool IsOverSheet => Holds(_box, _inWindow) && !(_editing is not null && Holds(_editBox, _inWindow)) && !Holds(_heldBox, _inWindow);

    private static bool Holds(in RendererCore.UI.Box box, Vector2 place) => place.X >= box.X && place.Y >= box.Y && place.X < box.X + box.Width && place.Y < box.Y + box.Height;

    private bool PointAt(Pointed now)
    {
        // Of several numbers in a field the one under the pointer is lit.
        if (now == _pointed) return now.Part == GraphPart.Field && now.Node!.Rows[now.Row].Words.Length > 1;
        if (now.Wire != _pointed.Wire) _wiresAreOld = true;
        _pointed = now;
        TellAbout(now);
        return true;
    }

    private CursorShape? ShapeOfPointer() => _hand switch
    {
        Hand.Slide => CursorShape.ResizeAll,
        Hand.Wire => CursorShape.PointingHand,
        Hand.CutLine => CursorShape.Crosshair,
        Hand.Number => CursorShape.ResizeEW,
        Hand.GroupSize => CursorShape.ResizeNWSE,
        not Hand.None => null,
        _ when !IsOverSheet => null,
        _ => _pointed.Part switch
        {
            GraphPart.Socket or GraphPart.More or GraphPart.Sign => CursorShape.PointingHand,
            GraphPart.Plate => _pointed.Spot == PlatePart.Whole ? null : CursorShape.PointingHand,
            GraphPart.GroupGrip => CursorShape.ResizeNWSE,
            GraphPart.Field when FieldAt(_pointed) is GraphNumber or GraphNumbers => CursorShape.ResizeEW,
            GraphPart.Field when FieldAt(_pointed) is GraphText => CursorShape.IBeam,
            GraphPart.Field when FieldAt(_pointed) is not GraphWords => CursorShape.PointingHand,
            _ => null,
        },
    };

    /// <summary>What a row's field holds; null where the value of the whole graph is taken that is named there.</summary>
    private static GraphField? FieldAt(in Pointed at) => at.Node?.SocketAt(at.Row) is { From: null } socket ? socket.Field : null;

    private void Roll(in PanelInput input)
    {
        const float SlideStep = 60;
        var (does, step) = (DoneBy(PointerAct.Wheel, input.Held), SlideStep / Sight.Zoom);
        if (input.Wheel.X != 0) Sight.At += new Vector2(input.Wheel.X * step, 0);
        else if (does == "slide-across") Sight.At -= new Vector2(input.Wheel.Y * step, 0);
        else if (does == "slide-down") Sight.At -= new Vector2(0, input.Wheel.Y * step);
        else if (input.Wheel.Y != 0) Sight.Step(MathF.Sign(input.Wheel.Y), input.Pointer - new Vector2(_box.X, _box.Y));
        _pointer = PlaceAt(_inWindow);
        PointAt(PartAt(_pointer));
        if (_hand != Hand.None) Carry();
    }

    // ---- A button goes down, and comes up where it went down

    private bool Down(in PanelInput input)
    {
        EndEditing();
        var on = PartAt(_pointer);
        PointAt(on);
        _handFrom = _pointer;
        if (input.Button is not (MouseButton.Left or MouseButton.Middle or MouseButton.Right)) return false;
        _press = new(on, input.Button, input.Pointer, input.Held, DoneBy(input.Button switch { MouseButton.Left => PointerAct.LeftDrag, MouseButton.Right => PointerAct.RightDrag, _ => PointerAct.MiddleDrag }, input.Held));
        if (input.Button != MouseButton.Left) return true;
        if (input.IsDouble && Twice(on))
        {
            _press = null;
            return true;
        }
        var (adds, cuts) = (input.Held.HasFlag(Mods.Shift), DoneBy(PointerAct.LeftClick, input.Held) == "cut-wire");
        _pressedPicked = on.Node is { } pressed && _picked.Contains(pressed.Node.Key);
        switch (on.Part)
        {
            case GraphPart.Map:
                _hand = Hand.Map;
                Carry();
                break;
            case GraphPart.Wire when cuts: Do(new GraphChange.Cut(on.Wire!.Value)); break;
            case GraphPart.Socket when cuts: Do(WiresAt(on.Node!.EndOf(on.Row)).Select(static wire => new GraphChange.Cut(wire)).ToArray()); break;
            case GraphPart.Wire:
                Pick([]);
                PickedWire = on.Wire;
                HasPicked();
                break;
            case GraphPart.More:
                if (!Sight.Opened.Remove(on.Node!.Node.Key)) Sight.Opened.Add(on.Node.Node.Key);
                break;
            case GraphPart.Node or GraphPart.Header or GraphPart.Field when on.Node!.Node.Key is var key && !_picked.Contains(key):
                if (adds) AddToPicked(key);
                else Pick([key]);
                break;
            case GraphPart.Group or GraphPart.GroupGrip when !_pickedGroups.Contains(on.Group!):
                if (!adds) Pick([], [on.Group!]);
                else if (_pickedGroups.Add(on.Group!)) HasPicked();
                break;
        }
        return true;
    }

    private bool Twice(in Pointed on)
    {
        switch (on.Part)
        {
            case GraphPart.Wire:
                if (_sheet.Find(on.Wire!.Value) is { IsArrow: true }) return false;
                Do(new GraphChange.Bend(on.Wire.Value, GraphArrange.OnGrid(_pointer)));
                return true;
            case GraphPart.Node or GraphPart.Header:
                Host.Open(on.Node!.Node.Key);
                return true;
            case GraphPart.Group:
                Rename(on.Group!);
                return true;
            default: return false;
        }
    }

    private void AddToPicked(string key)
    {
        PickedWire = null;
        _picked.Add(key);
        HasPicked();
    }

    /// <summary>The button came up. What was not dragged was clicked.</summary>
    private void Up()
    {
        var (press, hand) = (_press!, _hand);
        if (hand != Hand.None) Drop();
        LetGo();
        if (hand != Hand.None) return;
        if (press.Button == MouseButton.Right)
        {
            // What is clicked is what the menu is about.
            if (press.On.Node is { } about && !_picked.Contains(about.Node.Key)) Pick([about.Node.Key]);
            else if (press.On.Group is { } group && !_pickedGroups.Contains(group)) Pick([], [group]);
            else if (press.On.Wire is { } wire) PickWire(wire);
            _menuAt = _pointer;
            _lastUi!.ShowMenu(MenuAt(press.On));
            return;
        }
        if (press.Button != MouseButton.Left) return;
        var adds = press.Held.HasFlag(Mods.Shift);
        switch (press.On.Part)
        {
            case GraphPart.Ground when !adds && HasPickedAny: Pick([]); break;
            case GraphPart.Field: Edit(press.On); break;
            case GraphPart.Sign: Host.Press(press.On.Node!.Node.Key, press.On.Sign); break;
            case GraphPart.Plate: ClickPlate(press.On); break;
            // One of several that were picked: now it alone is, or with Shift it no longer.
            case GraphPart.Node or GraphPart.Header when _picked.Count > 1 && press.On.Node!.Node.Key is var key && _pressedPicked:
                if (!adds) Pick([key]);
                else if (_picked.Remove(key)) HasPicked();
                break;
        }
    }

    /// <summary>The node was picked already when the button went down on it.</summary>
    private bool _pressedPicked;

    private void LetGo()
    {
        foreach (var box in _sheet.Nodes) box.Fits = null;
        (_press, _hand, _wire, _guides, _between, _sizedGroup, _moved) = (null, Hand.None, new(), default, null, null, default);
        _from.Clear();
        _groupsFrom.Clear();
        _wiresAreOld = true;
        PointAt(IsOverSheet ? PartAt(_pointer) : default);
        shell.Redraw();
    }

    // ---- What is dragged

    /// <summary>The nodes and groups in the hand, with where they were; how far they were moved; and the lines they were drawn to.</summary>
    private readonly Dictionary<string, Vector2> _from = [], _groupsFrom = [];
    private Vector2 _moved;
    private (float? X, float? Y) _guides;
    /// <summary>The wire that a node is dropped on, and what of the node is joined with it.</summary>
    private (GraphWire Wire, GraphEnd In, GraphEnd Out)? _between;
    private GraphGroup? _sizedGroup;

    private sealed class WireInHand
    {
        /// <summary>The ends that stay where they are.</summary>
        public GraphEnd[] Fixed { get; init; } = [];
        /// <summary>The wires that were there and are taken off.</summary>
        public GraphWire[] Taken { get; init; } = [];
        /// <summary>It goes from a card to a card.</summary>
        public bool IsArrow { get; init; }
        /// <summary>It was led off the card that it begins at.</summary>
        public bool HasLeft { get; set; }
        /// <summary>What it would be joined with now.</summary>
        public NodeBox? Node { get; set; }
        public int Row { get; set; } = -1;
    }
    private WireInHand _wire = new();

    private (string Node, string Input, int Part, GraphField Before, double Value) _number;

    private IEnumerable<GraphWire> WiresAt(GraphEnd end) => _sheet.Model.Wires.Where(wire => wire.From == end || wire.To == end);

    /// <summary>A press has become a drag.</summary>
    private void Seize(Press press)
    {
        var on = press.On;
        _hand = press.Drags switch { "slide" => Hand.Slide, "cut-line" => Hand.CutLine, _ => Hand.None };
        if (_hand != Hand.None || press.Button != MouseButton.Left) return;
        if (SeizeArrow(press)) return;
        switch (on.Part)
        {
            case GraphPart.Ground:
                _hand = Hand.Box;
                break;
            case GraphPart.Socket when DoneBy(PointerAct.LeftClick, press.Held) != "cut-wire":
                TakeWire(on.Node!, on.Row, press.Drags == "take-wires");
                break;
            case GraphPart.Field when FieldAt(on) is GraphNumber { Look.ReadOnly: false } or GraphNumbers { Look.ReadOnly: false }:
                var (field, part) = (FieldAt(on)!, PartOf(on.Node!, on.Row, _handFrom));
                _number = (on.Node!.Node.Key, on.Node.SocketAt(on.Row)!.Name, part, field, field is GraphNumbers several ? several.Values[part] : ((GraphNumber)field).Value);
                _hand = Hand.Number;
                break;
            case GraphPart.Sign when !_picked.Contains(on.Node!.Node.Key):
                Pick([on.Node.Node.Key]);
                TakeNodes(on.Node.Node.Key);
                break;
            case GraphPart.Node or GraphPart.Header or GraphPart.Field or GraphPart.Sign: TakeNodes(on.Node!.Node.Key); break;
            case GraphPart.Group: TakeNodes(null); break;
            case GraphPart.GroupGrip:
                (_hand, _sizedGroup) = (Hand.GroupSize, _sheet.Model.Groups.First(group => group.Key == on.Group));
                break;
        }
    }

    private string? _lead;

    private void TakeNodes(string? lead)
    {
        (_hand, _lead) = (Hand.Nodes, lead);
        foreach (var key in _picked) _from[key] = _sheet.Find(key)!.At;
        foreach (var group in _sheet.Model.Groups)
        {
            if (!_pickedGroups.Contains(group.Key)) continue;
            // What lies in a group when it is taken goes with it.
            _groupsFrom[group.Key] = group.At;
            var (least, most) = (group.At, group.At + group.Size);
            foreach (var box in _sheet.Nodes)
                if (HoldsMiddle(group, box)) _from[box.Node.Key] = box.At;
            foreach (var other in _sheet.Model.Groups)
                if (other != group && other.At.X >= least.X && other.At.Y >= least.Y && other.At.X + other.Size.X <= most.X && other.At.Y + other.Size.Y <= most.Y) _groupsFrom[other.Key] = other.At;
        }
    }

    private void TakeWire(NodeBox box, int row, bool all)
    {
        var end = box.EndOf(row);
        // A new one goes out of an output, and for what runs comes to an input too, which takes as many as one likes.
        GraphWire[] there = (end.IsOutput || box.SocketAt(row)!.IsFlow) && !all ? [] : [.. WiresAt(end)];
        TakeWire(there.Length > 0 ? [.. there.Select(wire => end.IsOutput ? wire.To : wire.From)] : [end], there);
    }

    /// <summary>Takes a wire in the hand, and finds out where it could end.</summary>
    private void TakeWire(GraphEnd[] fixedEnds, GraphWire[] taken)
    {
        (_hand, _wire, _wiresAreOld) = (Hand.Wire, new() { Fixed = fixedEnds, Taken = taken }, true);
        foreach (var box in _sheet.Nodes)
        {
            box.Fits = new GraphFit[box.Rows.Length];
            for (var row = 0; row < box.Rows.Length; row++)
                if (box.HasSocket(row) && box.EndOf(row) is var end && end.IsOutput != fixedEnds[0].IsOutput)
                    box.Fits[row] = fixedEnds.Min(other => other.IsOutput ? Host.Fits(other, end) : Host.Fits(end, other));
        }
    }

    /// <summary>After the graph was another while something was in the hand: that is taken anew where it is still there.</summary>
    private void Catch()
    {
        switch (_hand)
        {
            case Hand.Wire when _wire.IsArrow && _sheet.Find(_wire.Fixed[0].Node) is not null: TakeArrow(_wire.Fixed[0], _wire.Taken); break;
            case Hand.Wire when !_wire.IsArrow && _wire.Fixed.All(end => _sheet.Find(end.Node)?.RowOf(end.Socket, end.IsOutput) >= 0): TakeWire(_wire.Fixed, _wire.Taken); break;
            case Hand.Wire: LetGo(); break;
            case Hand.Nodes:
                foreach (var key in _from.Keys.Where(key => _sheet.Find(key) is null).ToArray()) _from.Remove(key);
                if (_from.Count + _groupsFrom.Count > 0) CarryNodes();
                else LetGo();
                break;
        }
    }

    private void Carry()
    {
        switch (_hand)
        {
            case Hand.Nodes: CarryNodes(); break;
            case Hand.Wire when _wire.IsArrow: CarryArrow(); break;
            case Hand.Wire: CarryWire(); break;
            case Hand.CutLine: _wiresAreOld = true; break;
            case Hand.Slide:
                Sight.At += _handFrom - _pointer;
                _pointer = _handFrom;
                break;
            case Hand.Map:
                var (middle, share) = OnMap();
                var center = MapAt + new Vector2(MapWidth, MapHeight) / 2;
                Sight.At = middle + (_inWindow - new Vector2(_box.X, _box.Y) - center) / share - Size / Sight.Zoom / 2;
                break;
            case Hand.GroupSize when _sizedGroup is { } group:
                var end = _held.HasFlag(Mods.Alt) ? _pointer : GraphArrange.OnGrid(_pointer);
                _sizedGroup = group with { Size = Vector2.Max(end - group.At, new(LeastGroup)) };
                break;
            case Hand.Number: CarryNumber(); break;
        }
    }

    private const float LeastGroup = 72;

    private void CarryNodes()
    {
        var wanted = _pointer - _handFrom;
        _guides = default;
        if (!_held.HasFlag(Mods.Alt)) wanted = Snapped(wanted);
        _moved = wanted;
        foreach (var (key, from) in _from) _sheet.Find(key)!.At = from + wanted;
        _between = _from.Count == 1 && _groupsFrom.Count == 0 ? WireUnder(_sheet.Find(_from.Keys.First())!) : null;
        _wiresAreOld = true;
    }

    /// <summary>How far to move so that what is moved stands in a line with something near it, or else on the grid.</summary>
    private Vector2 Snapped(Vector2 wanted)
    {
        const float Reach = 7;
        if (_lead is null || _sheet.Find(_lead) is not { } lead)
        {
            var first = _groupsFrom.Values.FirstOrDefault();
            return GraphArrange.OnGrid(first + wanted) - first;
        }
        var (from, reach) = (_from[_lead], Reach / Sight.Zoom);
        var at = from + wanted;
        var (nearX, nearY) = (new Near(reach), new Near(reach));
        // A wire that would be straight counts for more than an edge.
        foreach (var wire in _sheet.Wires)
        {
            var isFrom = wire.From == lead;
            if (!isFrom && wire.To != lead || _from.ContainsKey((isFrom ? wire.To : wire.From).Node.Key)) continue;
            if (wire.IsArrow)
            {
                // An arrow is straight where the middles of both are in a line.
                var other = isFrom ? wire.To : wire.From;
                var middle = other.At + other.Size / 2;
                nearX.Try(middle.X - (at.X + lead.Size.X / 2), middle.X);
                nearY.Try(middle.Y - (at.Y + lead.Size.Y / 2), middle.Y);
                continue;
            }
            var (own, far) = isFrom ? (wire.From.SocketOf(wire.FromRow), wire.To.SocketOf(wire.ToRow)) : (wire.To.SocketOf(wire.ToRow), wire.From.SocketOf(wire.FromRow));
            nearY.Try(far.Y - (own.Y - lead.At.Y + at.Y), far.Y);
        }
        var (least, most) = (Sight.At, SeenEnd);
        foreach (var box in _sheet.Nodes)
        {
            if (box.Node.IsBend || _from.ContainsKey(box.Node.Key) || !box.Meets(least, most)) continue;
            nearX.Try(box.At.X - at.X, box.At.X);
            nearX.Try(box.End.X - (at.X + lead.Size.X), box.End.X);
            nearY.Try(box.At.Y - at.Y, box.At.Y);
            nearY.Try(box.End.Y - (at.Y + lead.Size.Y), box.End.Y);
        }
        _guides = (nearX.Line, nearY.Line);
        var onGrid = GraphArrange.OnGrid(at);
        return new Vector2(nearX.Line is null ? onGrid.X : at.X + nearX.By, nearY.Line is null ? onGrid.Y : at.Y + nearY.By) - from;
    }

    /// <summary>The nearest of several lines that something could be drawn to.</summary>
    private struct Near(float reach)
    {
        public float By;
        public float? Line;

        public void Try(float by, float line)
        {
            if (MathF.Abs(by) > reach || Line is not null && MathF.Abs(by) >= MathF.Abs(By)) return;
            (By, Line) = (by, line);
        }
    }

    /// <summary>The wire that goes through a node which is joined with nothing, where the node could go between. Into one that what runs takes a node may go that has its values already.</summary>
    private (GraphWire, GraphEnd, GraphEnd)? WireUnder(NodeBox box)
    {
        if (box.IsCard) return null;
        var (hasValues, isRun) = (false, false);
        for (var row = 0; row < box.Rows.Length; row++)
            if (box.Rows[row].IsJoined)
                if (box.SocketAt(row)!.IsFlow) isRun = true;
                else hasValues = true;
        if (isRun) return null;
        const int Places = 12;
        foreach (var wire in _sheet.Wires)
        {
            if (hasValues && !wire.From.SocketAt(wire.FromRow)!.IsFlow) continue;
            var curve = wire.Curve;
            if (!Enumerable.Range(1, Places - 1).Any(place => box.Holds(curve.At((float)place / Places)))) continue;
            var input = Enumerable.Range(0, box.Rows.Length).Where(row => box.Rows[row].Kind == RowKind.Input && box.HasSocket(row)).Select(box.EndOf).FirstOrDefault(end => Host.Fits(wire.Wire.From, end) == GraphFit.Yes);
            var output = Enumerable.Range(0, box.Rows.Length).Where(row => box.Rows[row].Kind == RowKind.Output).Select(box.EndOf).FirstOrDefault(end => Host.Fits(end, wire.Wire.To) == GraphFit.Yes);
            if (input.Node is not null && output.Node is not null) return (wire.Wire, input, output);
        }
        return null;
    }

    private void CarryWire()
    {
        const float Reach = 20;
        (_wire.Node, _wire.Row) = (null, -1);
        var nearest = Reach / Sight.Zoom;
        foreach (var box in _sheet.Nodes)
        {
            if (box.Fits is not { } fits || !box.Holds(_pointer, nearest)) continue;
            for (var row = 0; row < fits.Length; row++)
                if (fits[row] != GraphFit.No && Vector2.Distance(box.SocketOf(row), _pointer) is var far && far < nearest) (_wire.Node, _wire.Row, nearest) = (box, row, far);
        }
        if (_wire.Node is not null) return;
        // On a node it goes to the first that fits.
        var under = _sheet.Nodes.FindLast(box => box.Holds(_pointer));
        if (under?.Fits is not { } its) return;
        var first = Array.IndexOf(its, GraphFit.Yes);
        if (first < 0) first = Array.IndexOf(its, GraphFit.WithHelp);
        if (first >= 0) (_wire.Node, _wire.Row) = (under, first);
    }

    private void CarryNumber()
    {
        var look = _number.Before is GraphNumbers { Look: var several } ? several : ((GraphNumber)_number.Before).Look;
        var by = (_inWindow.X - _press!.InWindow.X) * PanelUi.SpeedOf(_number.Value, look) / (_held.HasFlag(Mods.Shift) ? 10 : 1);
        var value = PanelUi.DraggedTo(_number.Value + by, _number.Value, look);
        GraphField given = _number.Before is GraphNumbers numbers ? numbers.With(_number.Part, value) : (GraphNumber)_number.Before with { Value = value };
        Do(new GraphChange.Give(_number.Node, _number.Input, given), goesOn: true);
    }

    /// <summary>The button comes up: what was dragged stays where it is.</summary>
    private void Drop()
    {
        switch (_hand)
        {
            case Hand.Nodes:
                var changes = new List<GraphChange>();
                if (_moved != Vector2.Zero)
                {
                    changes.AddRange(_from.Select(each => new GraphChange.Move(each.Key, each.Value + _moved)));
                    changes.AddRange(_sheet.Model.Groups.Where(group => _groupsFrom.ContainsKey(group.Key)).Select(group => new GraphChange.SetGroup(group with { At = _groupsFrom[group.Key] + _moved })));
                }
                if (_between is var (wire, input, output)) changes.AddRange([new GraphChange.Join(wire.From, input), new GraphChange.Join(output, wire.To)]);
                Do(changes);
                break;
            case Hand.GroupSize when _sizedGroup is { } group: Do(new GraphChange.SetGroup(group)); break;
            case Hand.Box: PickBox(); break;
            case Hand.CutLine: Do([.. _sheet.Wires.Where(each => each.Curve.Crosses(_handFrom, _pointer)).Select(static each => new GraphChange.Cut(each.Wire))]); break;
            case Hand.Number: Host.EndStep(); break;
            case Hand.Wire when _wire.IsArrow: DropArrow(); break;
            case Hand.Wire: DropWire(); break;
        }
    }

    private void DropWire()
    {
        var wire = _wire;
        if (wire.Node is not { } box)
        {
            // Taken off and let go of in the open it is gone; a new one asks what it is to go to.
            if (wire.Taken.Length > 0) Do([.. wire.Taken.Select(static each => new GraphChange.Cut(each))]);
            else Ask(_pointer, wire.Fixed[0]);
            return;
        }
        var end = box.EndOf(wire.Row);
        GraphWire[] wanted = [.. wire.Fixed.Select(other => other.IsOutput ? new GraphWire(other, end) : new GraphWire(end, other))];
        if (wanted.All(each => wire.Taken.Any(taken => taken.From == each.From && taken.To == each.To))) return;
        if (box.Fits![wire.Row] == GraphFit.WithHelp)
        {
            if (Host.WaysBetween(wanted[0].From, wanted[0].To) is { Count: > 0 } ways) _lastUi!.ShowMenu(ways);
            return;
        }
        Do([.. wire.Taken.Select(static each => new GraphChange.Cut(each)), .. wanted.Select(static each => new GraphChange.Join(each.From, each.To))]);
    }

    private void PickBox()
    {
        var (least, most) = (Vector2.Min(_handFrom, _pointer), Vector2.Max(_handFrom, _pointer));
        var inside = _sheet.Nodes.Where(box => box.Meets(least, most)).Select(static box => box.Node.Key).ToArray();
        // A group is picked by its title, as it is taken: a box within it is for the nodes there.
        var groups = _sheet.Model.Groups.Where(group => group.At.X >= least.X && group.At.Y >= least.Y && group.At.X <= most.X && group.At.Y <= most.Y).Select(static group => group.Key).ToArray();
        if (_held.HasFlag(Mods.Alt))
        {
            _picked.ExceptWith(inside);
            _pickedGroups.ExceptWith(groups);
            HasPicked();
        }
        else if (_held.HasFlag(Mods.Shift)) Pick([.. _picked, .. inside], [.. _pickedGroups, .. groups]);
        else Pick(inside, groups);
    }

    /// <summary>What was dragged is where it was, and nothing was done.</summary>
    private void PutBack()
    {
        if (_hand == Hand.Number)
        {
            Do(new GraphChange.Give(_number.Node, _number.Input, _number.Before), goesOn: true);
            Host.EndStep();
        }
        foreach (var (key, from) in _from)
            if (_sheet.Find(key) is { } box) box.At = from;
        LetGo();
        // The button that is still held does nothing more.
        _press = null;
    }

    // ---- The view goes on while something is dragged to its edge

    private double _wentOnAt;

    private void GoOnAtEdge(PanelUi ui)
    {
        const float Edge = 28, Speed = 900;
        const double LongestStep = 0.05;
        if (_hand is not (Hand.Nodes or Hand.Box or Hand.Wire or Hand.CutLine)) return;
        var at = _inWindow - new Vector2(_box.X, _box.Y);
        float Beyond(float place, float room) => Math.Clamp(place < Edge ? (place - Edge) / Edge : place > room - Edge ? (place - room + Edge) / Edge : 0, -1, 1);
        var way = new Vector2(Beyond(at.X, _box.Width), Beyond(at.Y, _box.Height));
        var passed = Math.Min(LongestStep, ui.Now - _wentOnAt);
        _wentOnAt = ui.Now;
        if (way == Vector2.Zero) return;
        Sight.At += way * Speed * (float)passed / Sight.Zoom;
        _pointer = PlaceAt(_inWindow);
        Carry();
        ui.Wake(0);
    }
}
