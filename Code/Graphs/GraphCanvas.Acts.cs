// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

/// <summary>A side that nodes are drawn up to.</summary>
public enum GraphSide { Left, Middle, Right, Top, Center, Bottom }

/// <summary>What commands do to the sheet.</summary>
public sealed partial class GraphCanvas
{
    /// <summary>The menus of what is right-clicked: whoever has a command for one says so in its row.</summary>
    public const string GroundMenu = Commands + "ground", NodeMenu = Commands + "node", WireMenu = Commands + "wire", GroupMenu = Commands + "group";

    /// <summary>Where something new goes: to the pointer or where the menu was opened, or to the middle where that is elsewhere.</summary>
    public Vector2 PlaceForNew => _menuAt ?? (IsOverSheet ? _pointer : (Sight.At + SeenEnd) / 2);
    /// <summary>The same for a card, which goes beside the signs and below the cards that are there where nobody pointed to a place.</summary>
    public Vector2 PlaceForCard
    {
        get
        {
            const float Gap = GraphLook.GridStep, BesideSign = 3 * Gap;
            var place = PlaceForNew;
            if (_menuAt is not null || IsOverSheet) return place;
            var end = new Vector2(GraphLook.CardWidth + Gap, GraphLook.CardHeight + Gap);
            // It only ever goes right and down, so that it comes to an end.
            while (_sheet.Nodes.Find(box => box.At.X < place.X + end.X && box.At.X + box.Size.X + Gap > place.X && box.At.Y < place.Y + end.Y && box.At.Y + box.Size.Y + Gap > place.Y) is { } there)
            {
                if (there.Node.Card is { IsPill: true }) place.X = there.At.X + there.Size.X + BesideSign;
                else place.Y = there.At.Y + there.Size.Y + Gap;
            }
            return place;
        }
    }
    /// <summary>Where the sheet's menu was opened, as long as it is open.</summary>
    private Vector2? _menuAt;

    public void AskNew() => Ask(PlaceForNew);

    /// <summary>Opens the search for a node to stand in the picked wire.</summary>
    public void AskBetween()
    {
        if (PickedWire is { } wire) Ask(PlaceForNew, wire.From, wire.To);
    }

    /// <summary>Puts a point on the picked wire by which it can be led round something.</summary>
    public void Bend()
    {
        if (PickedWire is { } wire) Do(new GraphChange.Bend(wire, GraphArrange.OnGrid(PlaceForNew)));
    }

    private IReadOnlyList<MenuItem> MenuAt(in Pointed on) => on.Part switch
    {
        GraphPart.Plate => KeepMenu(on),
        GraphPart.Wire => Both(KeepMenu(on), shell.MenuOf(WireMenu)),
        GraphPart.Group or GraphPart.GroupGrip => shell.MenuOf(GroupMenu),
        _ when on.Node is { } box => Both(Both(KeepMenu(on), Host.MenuOf(box.Node.Key, on.Row >= 0 && box.Rows[on.Row].Kind == RowKind.Input ? box.SocketAt(on.Row)!.Name : null)), shell.MenuOf(NodeMenu)),
        _ => Both(Host.MenuOf(null, null), shell.MenuOf(GroundMenu)),
    };

    /// <summary>What the page has for it first, and below a line what every graph has.</summary>
    private static IReadOnlyList<MenuItem> Both(IReadOnlyList<MenuItem> own, IReadOnlyList<MenuItem> usual) =>
        own.Count == 0 || usual.Count == 0 ? [.. own, .. usual] : [.. own, usual[0] with { StartsGroup = true }, .. usual.Skip(1)];

    public bool HasPickedAny => _picked.Count + _pickedGroups.Count > 0 || PickedWire is not null;

    public void PickAll() => Pick(_sheet.Nodes.Select(static box => box.Node.Key), _sheet.Model.Groups.Select(static group => group.Key));

    public void PickNone() => Pick([]);

    /// <param name="joins">What came to each and what went on from it is joined, where it fits.</param>
    public void Delete(bool joins = false)
    {
        if (PickedWire is { } wire) Do(new GraphChange.Cut(wire));
        else if (_picked.Count + _pickedGroups.Count > 0) Do(new GraphChange.Remove([.. _picked], [.. _pickedGroups], joins));
    }

    public bool Copy()
    {
        if (_picked.Count + _pickedGroups.Count == 0 || Host.Copy(_picked, _pickedGroups) is not { } copy) return false;
        shell.Clipboard = copy;
        return true;
    }

    public void CutOut()
    {
        if (Copy()) Delete();
    }

    public bool CanPaste => Host.IsCopy(shell.Clipboard);

    /// <param name="keepsWires">What came from nodes that were not copied comes to the new ones too.</param>
    public void Paste(bool keepsWires = false)
    {
        if (CanPaste) Do(new GraphChange.Paste(shell.Clipboard, GraphArrange.OnGrid(PlaceForNew), keepsWires));
    }

    /// <summary>The picked once more, a little beside them. The clipboard keeps what it has.</summary>
    public void Duplicate(bool keepsWires = false)
    {
        const float Beside = 2 * GraphLook.GridStep;
        if (_picked.Count + _pickedGroups.Count == 0 || Host.Copy(_picked, _pickedGroups) is not { } copy) return;
        Do(new GraphChange.Paste(copy, GraphArrange.OnGrid(PickedBounds().Least + new Vector2(Beside)), keepsWires));
    }

    /// <summary>The graph can have groups.</summary>
    public bool TakesGroups => Host.TakesGroups;

    /// <summary>A wire is picked that can be led round something, and that a node can be put into: an arrow cannot.</summary>
    public bool HasPickedWire => PickedWire is { } wire && _sheet.Find(wire) is { IsArrow: false };

    /// <summary>A group round the picked nodes, or an empty one, whose title is typed at once.</summary>
    public void GroupPicked()
    {
        if (!TakesGroups) return;
        const float Beside = 24, Above = 36;
        var before = _sheet.Model.Groups.Select(static group => group.Key).ToHashSet();
        var place = GraphArrange.OnGrid(PlaceForNew);
        var (least, most) = _picked.Count > 0 ? _sheet.Bounds(box => _picked.Contains(box.Node.Key)) : (place, place + new Vector2(12 * GraphLook.GridStep, 8 * GraphLook.GridStep));
        if (_picked.Count > 0) (least, most) = (least - new Vector2(Beside, Above), most + new Vector2(Beside));
        Do(new GraphChange.SetGroup(new("", Say("group.new"), least, most - least)));
        Follow(null);
        if (_sheet.Model.Groups.FirstOrDefault(group => !before.Contains(group.Key)) is { } made) Rename(made.Key);
    }

    public void RenamePicked()
    {
        if (_picked.Count == 1) Rename(_picked.First());
        else if (_pickedGroups.Count == 1) Rename(_pickedGroups.First());
    }

    public void ToggleMap()
    {
        Sight.HasMap = !Sight.HasMap;
        shell.Redraw();
    }

    // ---- Order

    private NodeBox[] PickedBoxes => [.. _sheet.Nodes.Where(box => _picked.Contains(box.Node.Key))];

    private void Place(IEnumerable<(NodeBox Box, Vector2 At)> places) =>
        Do([.. places.Where(static each => each.At != each.Box.At).Select(static each => new GraphChange.Move(each.Box.Node.Key, each.At))]);

    /// <summary>Puts the picked nodes in columns by their wires, or all where fewer than two are picked.</summary>
    public void Arrange()
    {
        var boxes = PickedBoxes is { Length: > 1 } some ? some : [.. _sheet.Nodes];
        if (boxes.Length == 0) return;
        var corner = boxes.Aggregate(new Vector2(float.MaxValue), static (least, box) => Vector2.Min(least, box.At));
        var places = GraphArrange.Of(boxes, _sheet.Wires, GraphArrange.OnGrid(corner), GroupOf);
        var changes = boxes.Where(box => places[box.Node.Key] != box.At).Select(box => (GraphChange)new GraphChange.Move(box.Node.Key, places[box.Node.Key])).ToList();
        // A group goes with what is in it.
        foreach (var group in _sheet.Model.Groups)
        {
            var inside = boxes.Where(box => GroupOf(box) == group.Key).ToArray();
            if (inside.Length == 0) continue;
            var (least, most) = (inside.Aggregate(new Vector2(float.MaxValue), (before, box) => Vector2.Min(before, places[box.Node.Key])), inside.Aggregate(new Vector2(float.MinValue), (before, box) => Vector2.Max(before, places[box.Node.Key] + box.Size)));
            const float Beside = 24, Above = 36;
            var fitted = group with { At = least - new Vector2(Beside, Above), Size = most - least + new Vector2(2 * Beside, Beside + Above) };
            if (fitted != group) changes.Add(new GraphChange.SetGroup(fitted));
        }
        Do(changes);
        if (boxes.Length == _sheet.Nodes.Count) Frame(all: true);
    }

    /// <summary>The group a node lies in: the innermost, which is the last that has its middle.</summary>
    private string? GroupOf(NodeBox box) => _sheet.Model.Groups.LastOrDefault(group => HoldsMiddle(group, box))?.Key;

    private static bool HoldsMiddle(GraphGroup group, NodeBox box)
    {
        var (middle, most) = ((box.At + box.End) / 2, group.At + group.Size);
        return middle.X >= group.At.X && middle.Y >= group.At.Y && middle.X <= most.X && middle.Y <= most.Y;
    }

    /// <summary>Draws the picked nodes up to one line.</summary>
    public void Align(GraphSide side)
    {
        if (PickedBoxes is not { Length: > 1 } boxes) return;
        var (least, most) = _sheet.Bounds(box => _picked.Contains(box.Node.Key));
        var middle = (least + most) / 2;
        Place(boxes.Select(box => (box, side switch
        {
            GraphSide.Left => box.At with { X = least.X },
            GraphSide.Middle => box.At with { X = middle.X - box.Size.X / 2 },
            GraphSide.Right => box.At with { X = most.X - box.Size.X },
            GraphSide.Top => box.At with { Y = least.Y },
            GraphSide.Center => box.At with { Y = middle.Y - box.Size.Y / 2 },
            _ => box.At with { Y = most.Y - box.Size.Y },
        })));
    }

    /// <summary>Moves the picked nodes so that there is as much room between each two; the first and the last stay.</summary>
    public void Spread(bool across)
    {
        if (PickedBoxes is not { Length: > 2 } boxes) return;
        float At(NodeBox box) => across ? box.At.X : box.At.Y;
        float Long(NodeBox box) => across ? box.Size.X : box.Size.Y;
        Array.Sort(boxes, (first, second) => At(first).CompareTo(At(second)));
        var room = (At(boxes[^1]) - At(boxes[0]) - boxes[..^1].Sum(Long)) / (boxes.Length - 1);
        var next = At(boxes[0]);
        var places = new List<(NodeBox, Vector2)>();
        foreach (var box in boxes)
        {
            places.Add((box, across ? box.At with { X = next } : box.At with { Y = next }));
            next += Long(box) + room;
        }
        Place(places);
    }

    // ---- With the keys alone

    /// <summary>Goes from the picked node along its wires, or up and down to the nearest one.</summary>
    /// <param name="way">One to the left, right, up or down.</param>
    public void Go(Vector2 way)
    {
        if (_sheet.Nodes.Count == 0) return;
        if (_picked.Count == 0 || _sheet.Find(_picked.First()) is not { } from)
        {
            Show(_sheet.Nodes[0].Node.Key);
            return;
        }
        var next = way.X < 0 ? _sheet.Wires.FirstOrDefault(wire => wire.To == from).From : way.X > 0 ? _sheet.Wires.FirstOrDefault(wire => wire.From == from).To : null;
        next ??= _sheet.Nodes.Where(box => box != from && Vector2.Dot(box.At - from.At, way) > 0).MinBy(box =>
        {
            const float Aside = 3;
            var (far, along) = (box.At - from.At, Vector2.Dot(box.At - from.At, way));
            return along + Aside * (far - way * along).Length();
        });
        if (next is not null) Show(next.Node.Key);
    }

    /// <summary>Asks what is to go on from the picked node: what its first output fits.</summary>
    public void AskFromPicked()
    {
        const float Beside = 48;
        if (_picked.Count != 1 || _sheet.Find(_picked.First()) is not { } box || Enumerable.Range(0, box.Rows.Length).FirstOrDefault(row => box.Rows[row].Kind == RowKind.Output && box.HasSocket(row), -1) is not (>= 0 and var row)) return;
        Ask(new(box.End.X + Beside, box.At.Y), box.EndOf(row));
    }
}
