// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

/// <summary>Cards and the arrows between them, as the states of a machine: how they look, how an arrow is drawn from a card to another, and where the machine stands while it runs.</summary>
public sealed partial class GraphCanvas
{
    private readonly GraphArrowHeads _heads = new(), _handHeads = new(), _walkedHeads = new();
    private readonly GraphWires _walked = new();

    /// <summary>The next card that is pressed has an arrow drawn from it, rather than being moved.</summary>
    public bool DrawsArrows
    {
        get;
        set
        {
            field = value;
            shell.Redraw();
        }
    }

    // ---- How they look

    private void DrawCard(OwnPass pass, NodeBox box, Box whole, bool isPicked)
    {
        const float MarkSize = 10.5f, MarkInk = 0.72f, IconAt = 20, IconSize = 15, FaultSize = 14;
        var (node, card, zoom) = (box.Node, box.Node.Card!, Sight.Zoom);
        var family = _look.OfFamily(node.IsUnknown ? GraphLook.OtherFamily : node.Family);
        if (card.IsPill)
        {
            pass.Fill(whole, family, whole.Height / 2);
            DrawEdge(pass, box, whole, whole.Height / 2, isPicked);
            if (node.Icon is { } sign) pass.Icon(sign, OnPart(box.At + new Vector2(IconAt, box.Size.Y / 2)), _look.OnPill, IconSize * zoom);
            pass.Say(box.Title, whole.X + (whole.Width - box.TitleWidth * zoom + (node.Icon is null ? 0 : IconAt * zoom)) / 2, whole.Y + whole.Height / 2, _look.OnPill, GraphLook.TextSize * zoom, strong: true);
            return;
        }
        var round = GraphLook.CardRound * zoom;
        pass.Fill(whole, _look.Node, round);
        DrawEdge(pass, box, whole, round, isPicked);
        var (titleAt, ink) = (whole.Y + GraphLook.CardTitleAt * zoom, _look.Theme[Look.Ink.Text]);
        pass.Icon(node.Icon ?? "Circle", new(whole.X + IconAt * zoom, titleAt), Color.Mix(family, ink, 0.35f), IconSize * zoom);
        pass.Say(box.Title, whole.X + GraphLook.CardTitle * zoom, titleAt, ink, GraphLook.TextSize * zoom, strong: true);
        pass.Say(box.SmallTitle, whole.X + GraphLook.CardInset * zoom, whole.Y + GraphLook.CardWordsAt * zoom, _look.Theme[Look.Ink.Quiet], GraphLook.CardWordsSize * zoom);
        var right = whole.X + whole.Width - GraphLook.CardInset * zoom;
        if (node.Fault is not null)
        {
            pass.Icon("Warning", new(right - FaultSize * zoom / 2, titleAt), _look.Theme[Look.Ink.Fault], FaultSize * zoom);
            right -= (GraphLook.CardTitle - GraphLook.CardInset) * zoom;
        }
        if (card.Mark is { } mark) pass.Say(mark, right - pass.WidthOf(mark, MarkSize * zoom), titleAt, _look.Theme[Look.Ink.Quiet].WithAlpha(MarkInk), MarkSize * zoom);
    }

    private void TellArrow(in WireBox arrow, bool isLit, bool isCut)
    {
        const float Off = 0.38f;
        var color = arrow.Wire == PickedWire ? _look.Theme.Accent : arrow.Wire.IsWrong || isCut ? _look.Theme[Look.Ink.Fault] : isLit ? _look.OnHeader : _look.Arrow;
        if (arrow.Wire.IsOff) color = color.WithAlpha(color.A * Off);
        var curve = arrow.Curve;
        _wires.Add(curve, color, color, isLit ? LitWire : WireWidth, arrow.Wire.IsWrong || isCut ? Dash : 0);
        _heads.Add(curve.At(arrow.Lane.Spot), curve.WayAt(arrow.Lane.Spot), color, ArrowLane.HeadSize);
    }

    /// <summary>The heads of the arrows, and what stands beside each while it can be read.</summary>
    private void DrawArrows(OwnPass pass)
    {
        if (_heads.Count == 0) return;
        pass.Shade(_heads);
        if (Sight.Zoom < FieldsFrom) return;
        foreach (var wire in _sheet.Wires)
        {
            if (!wire.IsArrow || wire.Words.Length == 0 || _hand == Hand.Wire && _wire.Taken.Contains(wire.Wire)) continue;
            var (isPicked, size) = (wire.Wire == PickedWire, wire.WordsSize);
            var at = wire.WordsMiddle - size / 2;
            if (at.X > SeenEnd.X || at.Y > SeenEnd.Y || at.X + size.X < Sight.At.X || at.Y + size.Y < Sight.At.Y) continue;
            var box = Seen(at, size);
            // Another arrow may go behind the words.
            pass.Fill(box, _look.Ground.WithAlpha(0.82f), WordsRound * Sight.Zoom);
            var ink = isPicked ? _look.Theme.Accent : wire.Wire.IsWrong ? _look.Theme[Look.Ink.Fault] : _look.Theme[wire.Wire.IsOff ? Look.Ink.Off : Look.Ink.Quiet];
            pass.Say(wire.Words, box.X + WireBox.WordsInset * Sight.Zoom, box.Y + box.Height / 2, ink, GraphLook.CardWordsSize * Sight.Zoom);
        }
    }

    private const float WordsRound = 3;

    private bool AreWordsAt(in WireBox arrow, Vector2 place)
    {
        if (!arrow.IsArrow || arrow.Words.Length == 0 || Sight.Zoom < FieldsFrom) return false;
        var away = Vector2.Abs(place - arrow.WordsMiddle) * 2;
        return away.X <= arrow.WordsSize.X && away.Y <= arrow.WordsSize.Y;
    }

    // ---- An arrow in the hand

    private const string DrawArrowAct = "draw-arrow";

    /// <summary>An arrow is drawn from a card, or one that is there is taken by the end that is nearer.</summary>
    private bool SeizeArrow(Press press)
    {
        const float NearEnd = 0.35f;
        if (press.On.Node is { IsCard: true } card && (DrawsArrows || press.Drags == DrawArrowAct))
        {
            TakeArrow(new(card.Node.Key, "", true), []);
            return true;
        }
        if (press.On.Part != GraphPart.Wire || _sheet.Find(press.On.Wire!.Value) is not { IsArrow: true } arrow) return false;
        var curve = arrow.Curve;
        var (fromStart, fromEnd) = (Vector2.Distance(_handFrom, curve.From), Vector2.Distance(_handFrom, curve.To));
        if (MathF.Min(fromStart, fromEnd) < NearEnd * (fromStart + fromEnd)) TakeArrow(fromStart < fromEnd ? arrow.Wire.To : arrow.Wire.From, [arrow.Wire]);
        return true;
    }

    private void TakeArrow(GraphEnd fixedEnd, GraphWire[] taken)
    {
        (_hand, _wire, _wiresAreOld) = (Hand.Wire, new() { Fixed = [fixedEnd], Taken = taken, IsArrow = true }, true);
        CarryArrow();
    }

    private void CarryArrow()
    {
        var under = _sheet.Nodes.FindLast(box => box.IsCard && box.Holds(_pointer));
        var (from, to) = ArrowTo(under);
        // Where it is let go of on the card it began at, it is one from that card to itself, once it has left it.
        _wire.HasLeft |= under?.Node.Key != _wire.Fixed[0].Node;
        _wire.Node = under is not null && _wire.HasLeft && Host.Fits(from, to) != GraphFit.No ? under : null;
    }

    private (GraphEnd From, GraphEnd To) ArrowTo(NodeBox? card)
    {
        var (own, other) = (_wire.Fixed[0], card?.Node.Key ?? "");
        // One that is there keeps the name that tells it from others between the same two.
        return own.IsOutput ? (own, new(other, "", false)) : (new(other, _wire.Taken is [var taken, ..] ? taken.From.Socket : "", true), own);
    }

    private void DropArrow()
    {
        DrawsArrows = false;
        if (_wire.Node is { } card)
        {
            var (from, to) = ArrowTo(card);
            if (_wire.Taken is not [var taken, ..]) Do(new GraphChange.Join(from, to));
            else if (taken.From != from || taken.To != to) Do(new GraphChange.Lead(taken, from, to));
            return;
        }
        // In the open a new one asks for the card it is to go to. One that is there stays: it holds more than where it goes.
        if (_wire.Taken.Length == 0 && _wire.HasLeft && _sheet.Nodes.TrueForAll(box => !box.Holds(_pointer))) Ask(_pointer, _wire.Fixed[0]);
    }

    private void DrawArrowInHand(OwnPass pass)
    {
        if (_sheet.Find(_wire.Fixed[0].Node) is not { } own) return;
        _inHand.Clear();
        _handHeads.Clear();
        var isOut = _wire.Fixed[0].IsOutput;
        var curve = _wire.Node is { } card ? isOut ? ArrowLane.Alone.Between(own, card) : ArrowLane.Alone.Between(card, own)
            : isOut ? ArrowLane.Between(own.At, own.Size, _pointer, default) : ArrowLane.Between(_pointer, default, own.At, own.Size);
        if (_wire.Node is null && own.Holds(_pointer)) return;
        _inHand.Add(curve, _look.Theme.Accent, _look.Theme.Accent, LitWire);
        _handHeads.Add(curve.At(ArrowLane.Alone.Spot), curve.WayAt(ArrowLane.Alone.Spot), _look.Theme.Accent, ArrowLane.HeadSize);
        pass.Shade(_inHand);
        pass.Shade(_handHeads);
    }

    // ---- Where it stands while it runs

    private GraphWalk? _walk;

    private void FollowWalk()
    {
        if (Host.Walk == _walk) return;
        LeaveWalk();
        _walk = Host.Walk;
        if (_walk is not { } walk) return;
        _liveDrawing ??= new(this);
        walk.Changed += LiveChanged;
    }

    private void LeaveWalk()
    {
        if (_walk is { } walk) walk.Changed -= LiveChanged;
        _walk = null;
    }

    private void DrawWalk(OwnPass pass)
    {
        if (_walk is not { } walk) return;
        const float Ring = 2, BarHeight = 4, BarGround = 0.25f;
        var (zoom, color) = (Sight.Zoom, _look.Theme.Accent);
        foreach (var (key, share) in walk.At)
        {
            if (_sheet.Find(key) is not { IsCard: true } box) continue;
            var (whole, isPill) = (Seen(box.At, box.Size), box.Node.Card!.IsPill);
            pass.Edge(whole, color, Ring, isPill ? whole.Height / 2 : GraphLook.CardRound * zoom);
            if (isPill || share < 0) continue;
            var bar = new Box { X = whole.X + GraphLook.CardInset * zoom, Y = whole.Y + whole.Height - 2 * BarHeight * zoom, Width = whole.Width - 2 * GraphLook.CardInset * zoom, Height = BarHeight * zoom };
            pass.Fill(bar, color.WithAlpha(BarGround), bar.Height / 2);
            pass.Fill(bar with { Width = bar.Width * Math.Clamp(share, 0, 1) }, color, bar.Height / 2);
        }
        _walked.Clear();
        _walkedHeads.Clear();
        foreach (var (arrow, light) in walk.Lit())
        {
            if (_sheet.Find(arrow) is not { IsArrow: true } lit) continue;
            var (curve, faded) = (lit.Curve, color.WithAlpha(light));
            _walked.Add(curve, faded, faded, LitWire);
            _walkedHeads.Add(curve.At(lit.Lane.Spot), curve.WayAt(lit.Lane.Spot), faded, ArrowLane.HeadSize);
        }
        if (_walked.Count == 0) return;
        pass.Shade(_walked);
        pass.Shade(_walkedHeads);
        shell.DrawAgain(_liveDrawing!);
    }
}
