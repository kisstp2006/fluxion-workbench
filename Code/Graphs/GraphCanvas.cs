// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

/// <summary>A part of what a sheet shows, as what the pointer is at.</summary>
public enum GraphPart { Ground, Node, Header, Socket, Field, More, Wire, Group, GroupGrip, Map, Sign, Plate }

/// <summary>The sheet a graph is drawn on: nodes are moved, joined and changed there. It shows the graph of an <see cref="IGraphHost"/> and asks that
/// to change it; what is in sight and what is picked is its own.
/// <code>
/// public override void Draw(PanelUi ui) => _canvas.Draw(ui);
/// public override bool Handle(in PanelInput input) => _canvas.Handle(input);
/// </code></summary>
public sealed partial class GraphCanvas(Shell shell, IGraphHost host, GraphSight sight) : IOwnDrawing, IDisposable
{
    /// <summary>The place that keys and acts of the pointer are for in a key map while a sheet has them, and what the ids of its commands begin with.</summary>
    public const string KeyPlace = "graph", Commands = "fluxion.graphs.";
    private const string Sheet = "sheet", Words = "fluxion.graph.";
    /// <summary>From this near on fields and pictures are drawn and can be used, names and sockets, and titles.</summary>
    private const float FieldsFrom = 0.58f, NamesFrom = 0.33f, TitlesFrom = 0.15f;

    private readonly GraphSheet _sheet = new();
    private readonly GraphWires _wires = new(), _inHand = new();
    private readonly HashSet<string> _picked = [], _pickedGroups = [];
    private GraphLook _look = null!;
    /// <summary>The part of the window it is in, and where the pointer is on the sheet.</summary>
    private Box _box;
    private Vector2 _pointer;
    private bool _wiresAreOld = true;
    /// <summary>The nodes there were before something was added: those that are new are picked.</summary>
    private HashSet<string>? _beforeAdding;
    private (Vector2 Least, Vector2 Most)? _wantsFrame;
    /// <summary>The node that was to be shown before the sheet was drawn for the first time.</summary>
    private string? _shownFirst;

    public IGraphHost Host { get; } = host;
    public GraphSight Sight { get; } = sight;
    public IReadOnlyCollection<string> Picked => _picked;
    public IReadOnlyCollection<string> PickedGroups => _pickedGroups;
    public GraphWire? PickedWire { get; private set; }
    /// <summary>Raised when other nodes, groups or another wire are picked.</summary>
    public event Action? PickedChanged;

    private string Say(string word, params ReadOnlySpan<(string Name, object Value)> values) => shell.Words.Say(Words + word, values);

    /// <summary>The size of the part of the window it is in.</summary>
    private Vector2 Size => new(_box.Width, _box.Height);
    private Vector2 SeenEnd => Sight.At + Size / Sight.Zoom;

    /// <summary>The place of the sheet that is under one of the window.</summary>
    public Vector2 PlaceAt(Vector2 pointer) => Sight.At + (pointer - new Vector2(_box.X, _box.Y)) / Sight.Zoom;

    /// <summary>Where a place of the sheet is, from the upper left of its part of the window.</summary>
    private Vector2 OnPart(Vector2 place) => (place - Sight.At) * Sight.Zoom;

    /// <summary>Where a place of the sheet is in the window.</summary>
    internal Vector2 InWindow(Vector2 place) => new Vector2(_box.X, _box.Y) + OnPart(place);
    internal GraphSheet Laid => _sheet;

    // ---- What is picked

    public void Pick(IEnumerable<string> nodes, IEnumerable<string>? groups = null)
    {
        _picked.Clear();
        _pickedGroups.Clear();
        _picked.UnionWith(nodes);
        _pickedGroups.UnionWith(groups ?? []);
        PickedWire = null;
        HasPicked();
    }

    /// <summary>Picks a wire or an arrow, and nothing else.</summary>
    public void PickWire(GraphWire wire)
    {
        Pick([]);
        PickedWire = wire;
        HasPicked();
    }

    /// <summary>Something is dragged: what is changed by it is one step, which is not over yet.</summary>
    public bool IsInHand => _hand != Hand.None;

    private void HasPicked()
    {
        _wiresAreOld = true;
        shell.Redraw();
        PickedChanged?.Invoke();
    }

    /// <summary>Picks a node and brings it in sight, as for a problem that is with it.</summary>
    public void Show(string node)
    {
        // Before it was drawn nobody knows where anything is.
        _shownFirst = _lastUi is null ? node : null;
        Follow(null);
        if (_sheet.Find(node) is not { } box) return;
        Pick([node]);
        if (_box.Width > 0 && Sight.Zoom >= NamesFrom && box.Meets(Sight.At, SeenEnd) && box.At.X > Sight.At.X && box.At.Y > Sight.At.Y && box.End.X < SeenEnd.X && box.End.Y < SeenEnd.Y) return;
        _wantsFrame = (box.At, box.End);
    }

    /// <summary>Brings the picked in sight, or all.</summary>
    public void Frame(bool all)
    {
        var bounds = !all && _picked.Count + _pickedGroups.Count > 0 ? PickedBounds() : _sheet.Bounds();
        _wantsFrame = bounds;
        shell.Redraw();
    }

    private (Vector2 Least, Vector2 Most) PickedBounds()
    {
        var (least, most) = _picked.Count > 0 ? _sheet.Bounds(box => _picked.Contains(box.Node.Key)) : (new(float.MaxValue), new(float.MinValue));
        foreach (var group in _sheet.Model.Groups)
            if (_pickedGroups.Contains(group.Key)) (least, most) = (Vector2.Min(least, group.At), Vector2.Max(most, group.At + group.Size));
        return (least, most);
    }

    /// <summary>The places at which nodes are shown that nobody has placed yet, where that is the whole graph: what is done to it by others than the canvas gives them those
    /// first.</summary>
    public IReadOnlyList<GraphChange.Move> Unplaced => _sheet.Arranged is { } arranged ? [.. arranged.Select(static each => new GraphChange.Move(each.Key, each.Value))] : [];

    // ---- What is done to the graph

    /// <summary>Has the host do something, as one step. Nodes that nobody had placed yet are given the places they are shown at with it, so that
    /// nothing jumps when one is moved.</summary>
    private void Do(IReadOnlyList<GraphChange> changes, bool goesOn = false)
    {
        if (changes.Count == 0) return;
        if (_sheet.Arranged is not null && changes.Any(static change => change is GraphChange.Move or GraphChange.Add or GraphChange.Paste or GraphChange.SetGroup or GraphChange.Bend))
        {
            var moved = changes.OfType<GraphChange.Move>().Select(static move => move.Node).ToHashSet();
            changes = [.. Unplaced.Where(each => !moved.Contains(each.Node)), .. changes];
        }
        if (changes.Any(static change => change is GraphChange.Add or GraphChange.Paste)) _beforeAdding = [.. _sheet.Nodes.Select(static box => box.Node.Key)];
        Host.Do(changes, goesOn);
        shell.Redraw();
    }

    private void Do(GraphChange change, bool goesOn = false) => Do([change], goesOn);

    /// <summary>Takes over the graph as it is now, and lets go of what is no longer in it.</summary>
    private void Follow(PanelUi? ui)
    {
        ui ??= _lastUi;
        if (ui is null || !_sheet.Follow(Host.Graph, Sight.Opened, ui)) return;
        _wiresAreOld = true;
        var wasPointed = _pointed != default;
        (_pointed, _about) = (default, null);
        if (_beforeAdding is { } before)
        {
            _beforeAdding = null;
            Pick(_sheet.Nodes.Select(static box => box.Node.Key).Where(key => !before.Contains(key)).ToArray());
        }
        var gone = _picked.RemoveWhere(key => _sheet.Find(key) is null) + _pickedGroups.RemoveWhere(key => !_sheet.Model.Groups.Any(group => group.Key == key));
        // What stands beside it may be another by now.
        if (PickedWire is { } wire && (PickedWire = _sheet.Find(wire)?.Wire) is null) gone++;
        if (gone > 0) PickedChanged?.Invoke();
        // What is in the hand was measured before.
        if (_hand is not Hand.None) Catch();
        // The value under a pointer that rests is told on, as after a key put a stop on a node.
        else if (_live is not null && wasPointed && IsOverSheet) PointAt(PartAt(_pointer));
    }
    private PanelUi? _lastUi;

    // ---- What the pointer is at

    private readonly record struct Pointed(GraphPart Part, NodeBox? Node = null, int Row = -1, GraphWire? Wire = null, string? Group = null, GraphSignKind Sign = default, Told? Plate = null, PlatePart Spot = default);

    private Pointed _pointed;

    /// <summary>What is at a place of the sheet, the uppermost first.</summary>
    private Pointed PartAt(Vector2 place)
    {
        const float NearWire = 6;
        var zoom = Sight.Zoom;
        if (IsOnMap(OnPart(place))) return new(GraphPart.Map);
        if (PlateAt(OnPart(place)) is { } plate) return plate;
        for (var index = _sheet.Nodes.Count - 1; index >= 0; index--)
        {
            var box = _sheet.Nodes[index];
            if (!box.Holds(place, GraphLook.SocketReach)) continue;
            if (box.Node.IsBend) return new(GraphPart.Header, box);
            if (box.IsCard)
            {
                if (box.Holds(place)) return new(GraphPart.Header, box);
                continue;
            }
            if (zoom >= NamesFrom && SignAt(box, place) is { } sign) return new(GraphPart.Sign, box, Sign: sign);
            if (zoom >= NamesFrom && box.RowAt(place.Y) is >= 0 and var row)
            {
                var kind = box.Rows[row].Kind;
                if (kind != RowKind.More && box.HasSocket(row) && MathF.Abs(place.X - box.SocketOf(row).X) <= GraphLook.SocketReach) return new(GraphPart.Socket, box, row);
                if (!box.Holds(place)) continue;
                if (zoom < FieldsFrom) return new(GraphPart.Node, box, row);
                if (kind == RowKind.More) return new(GraphPart.More, box, row);
                if (box.Rows[row].FieldWidth > 0 && FieldOf(box, row).Holds(place)) return new(GraphPart.Field, box, row);
                return new(GraphPart.Node, box, row);
            }
            if (box.Holds(place)) return new(place.Y <= box.At.Y + GraphLook.Header ? GraphPart.Header : GraphPart.Node, box);
        }
        for (var index = _sheet.Wires.Count - 1; index >= 0; index--)
            if (_sheet.Wires[index] is var wire && (wire.Curve.IsNear(place, NearWire / zoom) || AreWordsAt(wire, place))) return new(GraphPart.Wire, Wire: wire.Wire);
        for (var index = _sheet.Model.Groups.Count - 1; index >= 0; index--)
        {
            var group = _sheet.Model.Groups[index];
            var (least, most) = (group.At, group.At + group.Size);
            if (place.X < least.X || place.Y < least.Y || place.X > most.X || place.Y > most.Y) continue;
            if (Vector2.Distance(place, most) <= GroupGrip / zoom) return new(GraphPart.GroupGrip, Group: group.Key);
            // Between its edges the sheet goes on: a group is taken by its title.
            if (place.Y <= least.Y + GroupTitle / MathF.Min(1, zoom)) return new(GraphPart.Group, Group: group.Key);
        }
        return new(GraphPart.Ground);
    }

    /// <summary>The input whose row is under a place of the window, for what is dropped there; null where none is.</summary>
    public GraphEnd? InputAt(Vector2 pointer) =>
        PartAt(PlaceAt(pointer)) is { Node: { } box, Row: >= 0 and var row } && box.Rows[row].Kind == RowKind.Input && box.EndOf(row) is var end ? end : null;

    /// <summary>For the tests: the wire at a place of the sheet.</summary>
    internal GraphWire? WireUnderPlace(Vector2 place) => PartAt(place).Wire;

    private const float GroupTitle = 26, GroupGrip = 16;

    private readonly record struct Field(Vector2 At, Vector2 Size)
    {
        public bool Holds(Vector2 place) => place.X >= At.X && place.Y >= At.Y && place.X <= At.X + Size.X && place.Y <= At.Y + Size.Y;
        public Box Box => new() { X = At.X, Y = At.Y, Width = Size.X, Height = Size.Y };
    }

    /// <summary>Where the field of a row is on the sheet.</summary>
    private static Field FieldOf(NodeBox box, int row)
    {
        var width = box.Rows[row].FieldWidth;
        return new(new(box.End.X - GraphLook.FieldInset - width, box.MiddleOf(row) - GraphLook.FieldHeight / 2), new(width, GraphLook.FieldHeight));
    }

    /// <summary>Which of several numbers in a field a place is at.</summary>
    private static int PartOf(NodeBox box, int row, Vector2 place)
    {
        var (field, count) = (FieldOf(box, row), box.Rows[row].Words.Length);
        return Math.Clamp((int)((place.X - field.At.X) / (field.Size.X / Math.Max(1, count))), 0, Math.Max(0, count - 1));
    }

    public void Dispose()
    {
        LeaveLive();
        _wires.Dispose();
        _inHand.Dispose();
        _litWires.Dispose();
        LeaveWalk();
        _heads.Dispose();
        _handHeads.Dispose();
        _walked.Dispose();
        _walkedHeads.Dispose();
    }
}
