// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Platform;
using Fluxion.Workbench.Graphs;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Tests;

/// <summary>Cards with arrows between them, as the states of a machine.</summary>
static partial class GraphTests
{
    private static readonly Vector2 SheetSize = new(1480, 880);

    private static void MachineAnew(TrialGraph trial, HandOn hand)
    {
        Anew(trial, hand);
        trial.Graph = TrialGraph.Machine();
        hand.Frames();
        trial.Canvas.Sight.Frame(new(-60, -60), new(1180, 470), SheetSize);
        hand.Frames();
    }

    private static void IsSeenAsAMachine(TrialGraph trial, HandOn hand, string theme)
    {
        hand.Shell.Settings.Set(hand.Shell.Settings.Of<string>(Looks.ThemeSetting), "fluxion." + theme, SettingPlace.User);
        MachineAnew(trial, hand);
        hand.Picture("graph-machine-" + theme);
        if (theme != "dark") return;
        hand.Click(Middle(hand, "jump", "move"));
        hand.Picture("graph-machine-picked");
        trial.Canvas.Sight.Frame(new(-1500, -900), new(2600, 1400), SheetSize);
        hand.Picture("graph-machine-far");
    }

    private static Vector2 MiddleOf(HandOn hand, string card) => hand.Canvas.Laid.Find(card) is { } box ? box.At + box.Size / 2 : default;
    private static WireBox ArrowOf(HandOn hand, string from, string to) => hand.Canvas.Laid.Wires.First(wire => wire.Wire.From.Node == from && wire.Wire.To.Node == to);
    private static Vector2 Middle(HandOn hand, string from, string to) => ArrowOf(hand, from, to).Curve.At(0.5f);
    private static string ArrowsOf(TrialGraph trial, string from) => string.Join(' ', trial.Graph.Wires.Where(wire => wire.From.Node == from).Select(static wire => wire.To.Node).Order());

    private static void DrawsArrows(TrialGraph trial, HandOn hand)
    {
        MachineAnew(trial, hand);
        // Those between the same two go side by side, and each from edge to edge.
        var (there, back) = (ArrowOf(hand, "idle", "move").Curve, ArrowOf(hand, "move", "idle").Curve);
        Check.True(there.From.X > hand.Canvas.Laid.Find("idle")!.End.X && there.To.X < hand.Canvas.Laid.Find("move")!.At.X, "it begins and ends outside of both");
        Check.True(MathF.Abs(there.From.Y - back.From.Y) is > 12 and < 24 && there.From.Y < back.From.Y, $"{there.From.Y} is above {back.From.Y}");
        // No words on those of another, though two arrows cross in the middle.
        var said = hand.Canvas.Laid.Wires.Where(static wire => wire.Words.Length > 0).ToList();
        foreach (var first in said)
            foreach (var second in said)
            {
                var (away, room) = (Vector2.Abs(first.WordsMiddle - second.WordsMiddle), (first.WordsSize + second.WordsSize) / 2);
                Check.True(first == second || away.X >= room.X || away.Y >= room.Y, $"{first.Words} is clear of {second.Words}");
            }

        // Two cards so near each other that no words fit between them: these stand past their edges.
        var apart = trial.Graph;
        trial.Graph = apart with { Nodes = [.. apart.Nodes.Select(static node => node.Key == "exit" ? node with { At = new(660 + 192 + 48, 168) } : node)] };
        hand.Frames();
        var near = ArrowOf(hand, "move", "exit");
        foreach (var card in (ReadOnlySpan<string>)["move", "exit"])
        {
            var box = hand.Canvas.Laid.Find(card)!;
            var (away, room) = (Vector2.Abs(near.WordsMiddle - box.At - box.Size / 2), (near.WordsSize + box.Size) / 2);
            Check.True(away.X >= room.X || away.Y >= room.Y, $"{near.Words} is clear of {card}");
        }
        trial.Graph = apart;
        hand.Frames();

        hand.Drag(MiddleOf(hand, "idle"), MiddleOf(hand, "jump"), Mods.Alt);
        Check.Same((ArrowsOf(trial, "idle"), trial.Asked.Count, trial.Asked[^1]), ("jump move", 1, "Join"), "an arrow more");
        Check.Same(At(trial, "idle"), new(264, 156), "and the card stays where it is");

        // Nothing leads into where a machine is come into, and what ends where it began is nothing.
        hand.Drag(MiddleOf(hand, "idle"), MiddleOf(hand, "entry"), Mods.Alt);
        hand.Drag(MiddleOf(hand, "idle") - new Vector2(40, 0), MiddleOf(hand, "idle") + new Vector2(40, 0), Mods.Alt);
        Check.Same(trial.Asked.Count, 1);

        // With the tool it needs no key, and the tool is put away afterwards.
        trial.Canvas.DrawsArrows = true;
        hand.Drag(MiddleOf(hand, "land"), MiddleOf(hand, "swim"));
        Check.Same((ArrowsOf(trial, "land"), trial.Canvas.DrawsArrows), ("idle land swim", false));
        hand.Hold(MiddleOf(hand, "land"), new(520, 440), Mods.Alt);
        hand.Picture("graph-machine-drawn");
        hand.Release(held: Mods.Alt);
        hand.Frames();

        // In the open it is asked what it is to lead to.
        hand.Key(Key.Enter);
        Check.Same(ArrowsOf(trial, "land"), "idle land made8 swim");
        // One from a card to itself leaves it and comes back.
        trial.Asked.Clear();
        var jump = MiddleOf(hand, "jump");
        hand.Hold(jump, jump + new Vector2(0, -60), Mods.Alt);
        hand.To(jump);
        hand.Release(held: Mods.Alt);
        hand.Frames();
        Check.Same((ArrowsOf(trial, "jump"), trial.Asked.Count), ("jump land move", 1));
    }

    private static void LeadsArrowsElsewhere(TrialGraph trial, HandOn hand)
    {
        MachineAnew(trial, hand);
        var arrow = ArrowOf(hand, "jump", "land").Curve;
        hand.Drag(arrow.At(0.93f), MiddleOf(hand, "swim"));
        Check.Same((ArrowsOf(trial, "jump"), trial.Asked[^1], trial.Steps.Count), ("move swim", "Lead", 1));
        Check.Same(ArrowOf(hand, "jump", "swim").Wire.Words, "grounded", "it is the same arrow");
        arrow = ArrowOf(hand, "jump", "swim").Curve;
        hand.Drag(arrow.At(0.07f), MiddleOf(hand, "idle"));
        Check.Same((ArrowsOf(trial, "jump"), ArrowsOf(trial, "idle")), ("move", "move swim"));
        // Let go of in the open it is where it was.
        arrow = ArrowOf(hand, "idle", "swim").Curve;
        hand.Drag(arrow.At(0.93f), new(1000, 400));
        Check.Same((ArrowsOf(trial, "idle"), trial.Asked.Count), ("move swim", 2));
    }

    private static void PicksArrows(TrialGraph trial, HandOn hand)
    {
        MachineAnew(trial, hand);
        var arrow = ArrowOf(hand, "any", "jump");
        hand.Click(arrow.WordsMiddle);
        Check.Same(trial.Canvas.PickedWire?.To.Node, "jump", "by its words");
        // It stays picked while what is said of it changes.
        trial.Graph = trial.Graph with { Wires = [.. trial.Graph.Wires.Select(static wire => wire.From.Node == "any" ? wire with { Words = "jump · 0.10 s" } : wire)] };
        hand.Frames();
        Check.Same(trial.Canvas.PickedWire?.Words, "jump · 0.10 s");
        trial.Canvas.Delete();
        hand.Frames();
        Check.Same((ArrowsOf(trial, "any"), trial.Canvas.PickedWire), ("", null));
        hand.Click(Middle(hand, "land", "land"));
        Check.Same(trial.Canvas.PickedWire?.From, new("land", "1", true), "one to itself");
        foreach (var (from, to) in (ReadOnlySpan<(string, string)>)[("idle", "move"), ("move", "idle")])
        {
            // Beside the middle, where another goes across both.
            hand.Click(ArrowOf(hand, from, to).Curve.At(0.3f));
            Check.Same(trial.Canvas.PickedWire?.From.Node, from, "each of two side by side");
        }
        hand.Click(MiddleOf(hand, "idle"));
        Check.Same((Picked(trial), trial.Canvas.PickedWire), ("idle", null));
        hand.Drag(MiddleOf(hand, "idle"), MiddleOf(hand, "idle") + new Vector2(0, 48));
        Check.Same(At(trial, "idle").Y, 204f);
    }

    private static void OrdersCards(TrialGraph trial, HandOn hand)
    {
        MachineAnew(trial, hand);
        trial.Graph = trial.Graph with { IsUnplaced = true, Nodes = [.. trial.Graph.Nodes.Select(static node => node with { At = default })] };
        hand.Frames();
        trial.Canvas.Frame(all: true);
        hand.Picture("graph-machine-ordered");
        var (entry, idle, move, exit) = (LaidAt("entry"), LaidAt("idle"), LaidAt("move"), LaidAt("exit"));
        Check.True(entry.X < idle.X && idle.X < move.X && move.X < exit.X, $"{entry} {idle} {move} {exit}");
        foreach (var first in hand.Canvas.Laid.Nodes)
            foreach (var second in hand.Canvas.Laid.Nodes)
                Check.True(first == second || !first.Meets(second.At - new Vector2(20), second.End + new Vector2(20)), $"{first.Node.Key} is clear of {second.Node.Key}");

        Vector2 LaidAt(string card) => hand.Canvas.Laid.Find(card)!.At;
    }

    private static void WalksOverCards(TrialGraph trial, HandOn hand)
    {
        MachineAnew(trial, hand);
        _seconds = 0;
        var walk = trial.Walk = new(static () => _seconds);
        hand.Frames();
        Rest(hand);
        var (shell, frames) = (hand.Shell, hand.Shell.FramesDrawn);
        walk.Stand([("move", 0.5f)]);
        walk.Went(trial.Graph.Wires.First(static wire => wire.From.Node == "idle"));
        shell.Turn();
        Check.Same((shell.FramesDrawn - frames, shell.Times.Last()!.Passes), (1L, 0), "one frame, and nothing is laid out");
        var move = hand.Canvas.Laid.Find("move")!;
        float LitAt(Vector2 place)
        {
            var picture = Picture.Of(shell, "graph-walk");
            var (at, scale) = (hand.Canvas.InWindow(place), shell.Scale);
            var color = picture[(int)(at.X * scale), (int)(at.Y * scale)];
            return color.Y - color.X;
        }
        var (done, left) = (new Vector2(move.At.X + 40, move.End.Y - 6), new Vector2(move.End.X - 40, move.End.Y - 6));
        Check.True(LitAt(done) > 0.3f && LitAt(left) < 0.25f, $"half of it is done: {LitAt(done):0.00}, {LitAt(left):0.00}");
        var onArrow = ArrowOf(hand, "idle", "move").Curve.At(0.2f);
        Check.True(LitAt(onArrow) > 0.3f, "the arrow is lit");
        _seconds = 1;
        walk.Stand([("move", 0.75f)]);
        shell.Turn();
        Check.True(LitAt(onArrow) < 0.1f && LitAt(done) > 0.3f, "the arrow faded, and the machine still stands there");
        Rest(hand);
        Check.True(shell.IsStill);
        trial.Walk = null;
        hand.Frames();
        Check.True(LitAt(done) < 0.1f);
    }

    /// <summary>As much as a large machine has.</summary>
    private static void IsQuickWithManyCards(TrialGraph trial, HandOn hand)
    {
        const int Cards = 200, Arrows = 600, Across = 20, Rounds = 40;
        MachineAnew(trial, hand);
        var cards = Enumerable.Range(0, Cards).Select(static index => TrialGraph.State("s" + index, "State " + index, index % Across * 360, index / Across * 168, "clip · loops")).ToArray();
        trial.Graph = new(cards, [.. Enumerable.Range(0, Arrows).Select(static index => TrialGraph.Arrow("s" + index % Cards, "s" + (index % Cards + (index / Cards) switch { 0 => 1, 1 => Across, _ => Cards - 1 }) % Cards, "" + index, "speed > " + index))], []);
        hand.Frames();
        trial.Canvas.Frame(all: true);
        hand.Picture("graph-machine-many");
        var sight = trial.Canvas.Sight;
        double Middle(Action act)
        {
            var times = new double[Rounds];
            for (var round = 0; round < Rounds; round++)
            {
                var clock = Stopwatch.StartNew();
                act();
                times[round] = clock.Elapsed.TotalMilliseconds;
            }
            Array.Sort(times);
            return times[Rounds / 2];
        }
        var far = Middle(() => Moved(hand));
        sight.Frame(new(0, 0), new(2600, 1500), new(1500, 900));
        hand.Frames();
        var near = Middle(() => Moved(hand));
        var place = new Vector2(900, 700);
        var picked = Middle(() => hand.Canvas.WireUnderPlace(place += new Vector2(3, 2)));
        Console.WriteLine($"  {Cards} cards, {Arrows} arrows: a frame {far:0.00} ms from afar and {near:0.00} ms near, picked in {picked:0.000} ms");
        const double MostFrame = 4, MostPick = 1;
        Check.True(far < MostFrame && near < MostFrame && picked < MostPick, $"{far:0.00} {near:0.00} {picked:0.000}");

        void Moved(HandOn by)
        {
            sight.At += new Vector2(3, 2);
            by.Shell.Redraw();
            by.Frames(1);
        }
    }
}
