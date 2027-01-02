// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

/// <summary>What is seen of a graph that runs: nodes and wires that light up, the last values on plates, and the node before which the game stands still. All that changes often is drawn by itself, over
/// a sheet that stays as it was.</summary>
public sealed partial class GraphCanvas
{
    private const string LiveSheet = "live", HeldId = "held.";

    private readonly GraphWires _litWires = new();
    private GraphLive? _live;
    private LiveDrawing? _liveDrawing;

    private sealed class LiveDrawing(GraphCanvas canvas) : IOwnDrawing
    {
        void IOwnDrawing.Draw(OwnPass pass)
        {
            canvas.DrawLive(pass);
            canvas.DrawWalk(pass);
        }
    }

    private void FollowLive()
    {
        if (Host.Live == _live) return;
        LeaveLive();
        _live = Host.Live;
        if (_live is not { } live) return;
        _liveDrawing ??= new(this);
        live.Changed += LiveChanged;
        live.HeldChanged += shell.Redraw;
        TellWatched();
    }

    private void LeaveLive()
    {
        if (_live is not { } live) return;
        live.Changed -= LiveChanged;
        live.HeldChanged -= shell.Redraw;
        (_live, _about) = (null, null);
        _plates.Clear();
    }

    private void LiveChanged() => shell.DrawAgain(_liveDrawing!);

    // ---- Which values are looked at

    /// <summary>A socket, or a wire, whose last value is told, or how often what runs went through it.</summary>
    /// <param name="End">The socket; that of a wire is the one it is from.</param>
    /// <param name="Wire">The wire that was pointed at.</param>
    /// <param name="Title">What stands before the value.</param>
    /// <param name="At">Where the plate begins on the sheet.</param>
    private sealed record Told(GraphEnd End, GraphWire? Wire, bool IsFlow, string Title, Vector2 At);

    /// <summary>What the pointer is at, and stays at while it goes to its plate.</summary>
    private Told? _about;
    private IReadOnlyCollection<GraphEnd> _watched = [];

    private enum PlatePart { Whole, Eye, Thing }
    /// <param name="Eye">Where it is kept in sight by a click.</param>
    /// <param name="Name">Where the thing that it is leads to.</param>
    private readonly record struct Plate(Told Of, Box Box, Box? Eye, Box? Name);
    /// <summary>The plates as they were drawn last, on the sheet's part of the window.</summary>
    private readonly List<Plate> _plates = [];

    /// <summary>Where a click on each plate in sight does something, in the window.</summary>
    internal IReadOnlyList<(Vector2? Eye, Vector2? Name)> PlateSpots => [.. _plates.Select(plate => (MiddleOf(plate.Eye), MiddleOf(plate.Name)))];
    private Vector2? MiddleOf(Box? box) => box is { } spot ? new Vector2(_box.X + spot.X + spot.Width / 2, _box.Y + spot.Y + spot.Height / 2) : null;

    private void TellAbout(in Pointed on)
    {
        if (_live is null) return;
        _about = on.Part switch
        {
            GraphPart.Plate => on.Plate,
            GraphPart.Socket when _hand == Hand.None => ToldAt(on.Node!, on.Row),
            // Its plate stays where the wire was come to, else it could not be gone to.
            GraphPart.Wire when _hand == Hand.None && _about?.Wire == on.Wire => _about,
            GraphPart.Wire when _hand == Hand.None && _sheet.Find(on.Wire!.Value) is { IsArrow: false } wire => new(wire.Wire.From, wire.Wire, wire.From.SocketAt(wire.FromRow)!.IsFlow, TitleOf(wire.To, wire.ToRow), _pointer),
            _ => null,
        };
        TellWatched();
    }

    private static Told? ToldAt(NodeBox box, int row) =>
        box.SocketAt(row) is { } socket && !box.Node.IsBend ? new(box.EndOf(row), null, socket.IsFlow, TitleOf(box, row), box.SocketOf(row)) : null;

    /// <summary>Where the value of a socket is from: that of an input which a wire comes to is what went out at its other end.</summary>
    private GraphEnd SourceOf(GraphEnd end)
    {
        const int MostBends = 32;
        for (var bends = 0; bends < MostBends && !end.IsOutput && _sheet.WireInto(end) is { } wire; bends++)
        {
            end = wire.Wire.From;
            if (wire.From.Node is { IsBend: true, Inputs: [var before, ..] }) end = new(end.Node, before.Name, false);
        }
        return end;
    }

    private static string TitleOf(NodeBox box, int row) => box.SocketAt(row)!.Title is { Length: > 0 } title ? title : box.Node.Title;

    private void TellWatched()
    {
        if (_live is null) return;
        var wanted = Sight.Kept.Select(SourceOf).ToHashSet();
        if (_about is { IsFlow: false } about) wanted.Add(SourceOf(about.End));
        if (wanted.SetEquals(_watched)) return;
        _watched = wanted;
        Host.Watch(wanted);
    }

    /// <summary>Whether the last value of a socket stays in sight.</summary>
    public bool Keeps(GraphEnd end) => Sight.Kept.Contains(end);

    /// <summary>Has the last value of a socket stay in sight while the graph runs, or no longer.</summary>
    public void Keep(GraphEnd end, bool isKept)
    {
        if (!(isKept ? Sight.Kept.Add(end) : Sight.Kept.Remove(end))) return;
        TellWatched();
        shell.Redraw();
    }

    // ---- What changes often

    private void DrawLive(OwnPass pass)
    {
        if (_live is not { } live) return;
        live.Seen();
        var (now, waits) = (live.Now, double.PositiveInfinity);
        var (accent, least, most) = (_look.Theme.Accent, Sight.At, SeenEnd);
        // The sheet has these wires drawn under its nodes.
        _litWires.Clear();
        foreach (var (wire, strength, wait) in live.LitWires(now))
        {
            waits = Math.Min(waits, wait);
            if (_sheet.Find(wire) is not { } box || !IsInSight(box.Curve)) continue;
            var color = accent.WithAlpha(strength);
            _litWires.Add(box.Curve, color, color, LitWire);
        }
        foreach (var (node, strength, wait) in live.LitNodes(now))
        {
            waits = Math.Min(waits, wait);
            if (_sheet.Find(node) is not { Node.IsBend: false } box || !box.Meets(least, most)) continue;
            DrawLitEdge(pass, box, accent.WithAlpha(strength));
        }
        if (live.Held is { } held && _sheet.Find(held.Node) is { } stands) DrawHeldNode(pass, stands);
        DrawMap(pass);
        _plates.Clear();
        if (_hand == Hand.None && _pointed is { Node: { Node.IsBend: false } pointed } && live.RunsOf(pointed.Node.Key) is { All: > 0 } runs)
        {
            DrawRuns(pass, pointed, runs);
            if (runs.Rate > 0) waits = Math.Min(waits, RateShownFor);
        }
        if (live.Held is not null && Sight.Zoom >= FieldsFrom) DrawAll(pass, live);
        if (Sight.Zoom >= NamesFrom)
            foreach (var end in Sight.Kept)
                if (_sheet.Find(end.Node) is { } box && box.Meets(least, most) && box.RowOf(end.Socket, end.IsOutput) is >= 0 and var row && ToldAt(box, row) is { } kept) DrawPlate(pass, live, kept);
        if (_about is { } about && _hand == Hand.None && (about.Wire is not null || !Keeps(about.End) || Sight.Zoom < NamesFrom))
        {
            DrawPlate(pass, live, about);
            if (about.IsFlow && RunsOf(live, about).Rate > 0) waits = Math.Min(waits, RateShownFor);
        }
        if (double.IsFinite(waits)) shell.DrawAgain(_liveDrawing!, waits);

        bool IsInSight(in GraphCurve curve)
        {
            var (first, last) = (Vector2.Min(curve.From, curve.To) - new Vector2(curve.Pull), Vector2.Max(curve.From, curve.To) + new Vector2(curve.Pull));
            return first.X <= most.X && first.Y <= most.Y && last.X >= least.X && last.Y >= least.Y;
        }
    }

    /// <summary>How often a wire was taken, or for a socket its node.</summary>
    private static (long All, double Rate) RunsOf(GraphLive live, Told told) => told.Wire is { } wire ? live.RunsOf(wire) : live.RunsOf(told.End.Node);

    /// <summary>How often the count of what the pointer is at is looked at again, in seconds.</summary>
    private const double RateShownFor = 0.5;
    private const float PlateHeight = 22, SmallPlate = 17, PlateInset = 8, PlateGap = 6, PlateIcon = 14, BesideSocket = 10, AboveSocket = 3, MostValue = 260;

    /// <summary>An edge under the ends of the wires.</summary>
    private void DrawLitEdge(OwnPass pass, NodeBox box, Color color)
    {
        var whole = Seen(box.At, box.Size);
        pass.Edge(whole, color, LitWire, GraphLook.Round * Sight.Zoom);
        if (Sight.Zoom >= NamesFrom)
            for (var row = 0; row < box.Rows.Length; row++)
                if (box.HasSocket(row)) DrawSocket(pass, box, row, box.SocketAt(row)!, box.Rows[row].IsJoined, box.Fits is { } fits && fits[row] == GraphFit.No);
        DrawStop(pass, box, whole);
    }

    /// <summary>An edge, and an arrow before the title: it is seen without its colour too.</summary>
    private void DrawHeldNode(OwnPass pass, NodeBox box)
    {
        const float ArrowSize = 22, ArrowBeside = 24;
        var whole = Seen(box.At, box.Size);
        DrawLitEdge(pass, box, _look.Theme.Accent);
        var size = ArrowSize * MathF.Max(Sight.Zoom, NamesFrom);
        pass.Icon(Icons.ArrowRight, new(whole.X - ArrowBeside * size / ArrowSize, whole.Y + MathF.Min(whole.Height, GraphLook.Header * Sight.Zoom) / 2), _look.Theme.Accent, size);
    }

    /// <summary>How often a node runs, over its upper right corner.</summary>
    private void DrawRuns(OwnPass pass, NodeBox box, (long All, double Rate) runs)
    {
        const double Often = 0.95;
        const float Above = 4;
        var shades = _lastUi!.Shades;
        var words = runs.Rate >= Often ? Say("live.rate", ("count", Math.Round(runs.Rate))) : Say("live.ran", ("count", runs.All));
        var (whole, letters) = (Seen(box.At, box.Size), shades.SmallTextSize);
        var width = pass.WidthOf(words, letters) + 2 * PlateInset;
        var plate = new Box { X = whole.X + whole.Width - width, Y = whole.Y - PlateHeight - Above, Width = width, Height = PlateHeight };
        pass.Fill(plate, shades.Plate, shades.SmallRound);
        pass.Say(words, plate.X + PlateInset, plate.Y + PlateHeight / 2, shades.Quiet, letters);
    }

    /// <summary>While the game stands still, each value that is told stands at its output, on a plate of its own that cannot be clicked.</summary>
    private void DrawAll(OwnPass pass, GraphLive live)
    {
        const float Most = 120;
        var shades = _lastUi!.Shades;
        foreach (var (end, value) in live.Values)
        {
            if (!end.IsOutput || Keeps(end) || _sheet.Find(end.Node) is not { } box || !box.Meets(Sight.At, SeenEnd) || box.RowOf(end.Socket, true) is not (>= 0 and var row)) continue;
            var (words, letters, socket) = (pass.Fitting(value.Words, Most, shades.SmallTextSize, strong: true), shades.SmallTextSize, OnPart(box.SocketOf(row)));
            var plate = new Box { X = socket.X + BesideSocket, Y = socket.Y - SmallPlate - 1, Width = pass.WidthOf(words, letters, strong: true) + PlateInset, Height = SmallPlate };
            pass.Fill(plate, shades.Plate, shades.SmallRound);
            pass.Say(words, plate.X + PlateInset / 2, plate.Y + SmallPlate / 2, shades.Accent, letters, strong: true);
        }
    }

    private void DrawPlate(OwnPass pass, GraphLive live, Told told)
    {
        var (shades, letters) = (_lastUi!.Shades, _lastUi.Shades.TextSize);
        LiveValue? value = null;
        string title, words;
        if (told.IsFlow)
        {
            var runs = RunsOf(live, told).All;
            (title, words) = (told.Title, runs > 0 ? Say("live.ran", ("count", runs)) : Say("live.never"));
        }
        else if ((value = live.Values.GetValueOrDefault(SourceOf(told.End))) is not null) (title, words) = (Say("live.last", ("name", told.Title)), pass.Fitting(value.Words, MostValue, letters, strong: true));
        else (title, words) = (told.Title, Say("live.none"));

        var (isKnown, hasEye) = (value is not null, !told.IsFlow);
        var (wide, said) = (pass.WidthOf(title, letters), pass.WidthOf(words, letters, strong: isKnown));
        var width = PlateInset + wide + PlateGap + (value?.Color is null ? 0 : PlateIcon + PlateGap) + (value?.Icon is null ? 0 : PlateIcon + PlateGap) + said + (hasEye ? PlateGap + PlateIcon : 0) + PlateInset;
        var socket = OnPart(told.At);
        var (x, y) = (told.Wire is null && !told.End.IsOutput ? socket.X - BesideSocket - width : socket.X + BesideSocket, socket.Y - PlateHeight - AboveSocket);
        var plate = new Box { X = Math.Clamp(x, 0, MathF.Max(0, pass.Size.X - width)), Y = Math.Clamp(y, 0, MathF.Max(0, pass.Size.Y - PlateHeight)), Width = width, Height = PlateHeight };
        pass.Fill(plate, shades.Plate, shades.SmallRound);
        pass.Edge(plate, shades.Line, 1, shades.SmallRound);
        var (at, middle) = (plate.X + PlateInset, plate.Y + PlateHeight / 2);
        pass.Say(title, at, middle, shades.Quiet, letters);
        at += wide + PlateGap;
        if (value?.Color is { } color)
        {
            const float SwatchRound = 2;
            var swatch = new Box { X = at, Y = middle - PlateIcon / 2, Width = PlateIcon, Height = PlateIcon };
            pass.Fill(swatch, color.WithAlpha(1), SwatchRound);
            pass.Edge(swatch, shades.Line, 1, SwatchRound);
            at += PlateIcon + PlateGap;
        }
        if (value?.Icon is { } icon)
        {
            pass.Icon(icon, new(at + PlateIcon / 2, middle), shades.Quiet, PlateIcon);
            at += PlateIcon + PlateGap;
        }
        pass.Say(words, at, middle, isKnown ? shades.Accent : shades.Off, letters, strong: isKnown);
        Box? name = value?.Thing is null ? null : new Box { X = at, Y = plate.Y, Width = said, Height = PlateHeight };
        // What leads somewhere is lined under.
        if (name is { } thing) pass.Fill(new Box { X = thing.X, Y = middle + letters / 2 + 1, Width = thing.Width, Height = 1 }, shades.Accent.WithAlpha(_pointed is { Part: GraphPart.Plate, Spot: PlatePart.Thing } && _about == told ? 1 : 0.4f));
        at += said + PlateGap;
        Box? eye = null;
        if (hasEye)
        {
            var isKept = Keeps(told.End);
            eye = new Box { X = at - PlateGap / 2, Y = plate.Y, Width = PlateIcon + PlateGap, Height = PlateHeight };
            pass.Icon(Icons.Eye, new(at + PlateIcon / 2, middle), isKept ? shades.Accent : _pointed is { Part: GraphPart.Plate, Spot: PlatePart.Eye } && _about == told ? shades.Text : shades.Off, PlateIcon);
        }
        _plates.Add(new(told, plate, eye, name));
    }

    /// <summary>The plate at a place of the sheet's part of the window.</summary>
    private Pointed? PlateAt(Vector2 place)
    {
        if (_live is null || _hand != Hand.None) return null;
        var index = _plates.FindLastIndex(plate => Holds(plate.Box, place));
        if (index < 0) return null;
        var plate = _plates[index];
        return new(GraphPart.Plate, Plate: plate.Of, Spot: plate.Eye is { } eye && Holds(eye, place) ? PlatePart.Eye : plate.Name is { } name && Holds(name, place) ? PlatePart.Thing : PlatePart.Whole);
    }

    private void ClickPlate(in Pointed on)
    {
        var end = on.Plate!.End;
        if (on.Spot == PlatePart.Eye) Keep(end, !Keeps(end));
        else if (on.Spot == PlatePart.Thing && _live?.Values.GetValueOrDefault(SourceOf(end))?.Thing is { } thing) Host.OpenThing(thing);
    }

    /// <summary>What can be done with the value at what is right-clicked.</summary>
    private IReadOnlyList<MenuItem> KeepMenu(in Pointed on)
    {
        GraphEnd? about = on switch
        {
            { Plate: { IsFlow: false } plate } => plate.End,
            { Wire: { } wire } when _sheet.Find(wire) is { } laid && !laid.From.SocketAt(laid.FromRow)!.IsFlow => wire.From,
            { Part: GraphPart.Socket, Node: { } node } when !node.SocketAt(on.Row)!.IsFlow => node.EndOf(on.Row),
            _ => null,
        };
        if (_live is null || about is not { } end) return [];
        var isKept = Keeps(end);
        return [new(Say("live.keep"), () => Keep(end, !isKept)) { Icon = Icons.Eye, Ticked = isKept }];
    }

    // ---- What stands still

    /// <summary>Where the buttons are of what stands still, in the window: there the sheet takes no clicks.</summary>
    private Box _heldBox;

    /// <summary>The plate of the node before which the game stands, below it.</summary>
    /// <returns>How much room it takes there.</returns>
    private float DrawHeldPlate(PanelUi ui)
    {
        const float Below = 6;
        _heldBox = default;
        if (_live?.Held is not { } held || _sheet.Find(held.Node) is not { } box) return 0;
        var whole = Seen(box.At, box.Size);
        using (ui.At(whole.X, whole.Y + whole.Height + Below))
        using (ui.Plate())
        {
            ui.Text(held.Words ?? Say("live.held"), strong: true);
            for (var index = 0; index < held.Buttons.Count; index++)
            {
                var button = held.Buttons[index];
                if (ui.Tool(HeldId + index, button.Icon, button.Title, raised: true, enabled: button.Enabled, tip: button.Keys)) button.Do();
                if (ui.BoxOf(HeldId + index) is not { } its) continue;
                if (index == 0) _heldBox = its;
                else _heldBox.Width = its.X + its.Width - _heldBox.X;
            }
        }
        const float Inset = 4;
        return ui.Shades.RowHeight + 2 * Inset + Below;
    }
}
