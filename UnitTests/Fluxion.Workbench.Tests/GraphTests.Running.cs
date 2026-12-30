// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Platform;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Graphs;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Tests;

/// <summary>A graph of what runs: the wires it takes, the signs of its nodes, and what is seen of it while it does.</summary>
static partial class GraphTests
{
    /// <summary>The clock of what runs, turned by hand.</summary>
    private static double _seconds;

    private static void DoorAnew(TrialGraph trial, HandOn hand, bool runs = false)
    {
        Anew(trial, hand);
        trial.Graph = TrialGraph.Door();
        (trial.TakesStops, trial.Live) = (true, runs ? new GraphLive(static () => _seconds) : null);
        trial.Canvas.Sight.Kept.Clear();
        hand.Shell.PointerMoved(1, 1);
        hand.Frames();
        // At its own size, with room round it.
        trial.Canvas.Sight.Frame(new(-60, -130), new(1240, 560), new(1500, 900));
        hand.Shell.Redraw();
        hand.Frames();
    }

    private static string WiresOf(TrialGraph trial, string node, string exit) =>
        string.Join(' ', trial.Graph.Wires.Where(wire => wire.From == new GraphEnd(node, exit, true)).Select(static wire => $"{wire.To.Node}.{wire.To.Socket}"));

    private static void JoinsWhatRuns(TrialGraph trial, HandOn hand)
    {
        DoorAnew(trial, hand);
        // Exits stand at the right below where it comes in, and before the values.
        var swing = hand.Canvas.Laid.Find("swing")!;
        Check.Same(string.Join(' ', Enumerable.Range(0, swing.Rows.Length).Select(row => swing.SocketAt(row)?.Name ?? "more")), "go done what angle time more");

        // One wire goes out of an exit: the next takes its place, and the one before is not taken in the hand.
        hand.Drag(hand.Socket("if", "yes", true), hand.Socket("show", "go"));
        Check.True(WiresOf(trial, "if", "yes") == "show.go" && WiresOf(trial, "if", "no") == "show.go", "two come to one entry, and one goes out of an exit");
        Check.Same(string.Join(" | ", trial.Asked), "Join");
        // Backwards, from an entry that has wires already: they stay.
        hand.Drag(hand.Socket("show", "go"), hand.Socket("near", "then", true));
        Check.Same(string.Join(' ', trial.Graph.Wires.Where(static wire => wire.To == new GraphEnd("show", "go", false)).Select(static wire => wire.From.Socket)), "no yes then");
        // Those that come to an entry are taken to another with Ctrl.
        hand.Drag(hand.Socket("show", "go"), hand.Socket("swing", "go"), Mods.Control);
        Check.True(WiresOf(trial, "if", "yes") == "swing.go" && WiresOf(trial, "if", "no") == "swing.go" && WiresOf(trial, "near", "then") == "swing.go", string.Join(" | ", trial.Asked));
        // A value does not fit an entry.
        var before = trial.Asked.Count;
        hand.Hold(hand.Socket("may", "yes", true), hand.Socket("show", "go"));
        Check.Same(hand.Canvas.Laid.Find("show")!.Fits![0], GraphFit.No);
        hand.Key(Key.Escape);
        hand.Release();
        Check.Same(trial.Asked.Count, before);

        // Cut, and bent: what runs goes on through the bend.
        DoorAnew(trial, hand);
        var wire = hand.Canvas.Laid.Wires.First(static each => each.Wire.From.Socket == "no");
        hand.Click(wire.Curve.At(0.5f), Mods.Alt);
        Check.Same(WiresOf(trial, "if", "no"), "");
        wire = hand.Canvas.Laid.Wires.First(static each => each.Wire.From.Socket == "then");
        hand.Click(wire.Curve.At(0.6f));
        hand.Press(isDouble: true);
        hand.Release();
        hand.Frames();
        Check.True(trial.Graph.Nodes[^1] is { IsBend: true, Inputs: [{ IsFlow: true }], Outputs: [{ IsFlow: true }] } bend && WiresOf(trial, "near", "then") == bend.Key + ".in" && WiresOf(trial, bend.Key, "out") == "if.go");

        // A node dropped on the wire goes between, with the values it has.
        DoorAnew(trial, hand);
        trial.Graph = trial.Graph with
        {
            Nodes = [.. trial.Graph.Nodes, TrialGraph.Of("play", "between", 264, 420)],
            Wires = [.. trial.Graph.Wires, TrialGraph.Wire("near", "who", "between", "at")],
        };
        hand.Frames();
        wire = hand.Canvas.Laid.Wires.First(static each => each.Wire.From.Socket == "then");
        hand.Drag(hand.Title("between"), wire.Curve.At(0.5f) + new Vector2(-30, 0));
        Check.True(WiresOf(trial, "near", "then") == "between.go" && WiresOf(trial, "between", "done") == "if.go" && trial.Asked.Count == 1, string.Join(" | ", trial.Asked));
        // Taken away with joins the way goes on without it.
        trial.Canvas.Pick(["between"]);
        trial.Canvas.Delete(joins: true);
        hand.Frames();
        Check.Same(WiresOf(trial, "near", "then"), "if.go");
        // What was let go of in the open asks what comes next, and takes the place of what came before.
        hand.Drag(hand.Socket("play", "done", true), new(1000, 240));
        Check.True(hand.Shell.Ui.IsPopupOpen);
        hand.Key(Key.Escape);
        hand.Key(Key.Escape);
        Check.Same(WiresOf(trial, "play", "done"), "swing.go");
    }

    private static void HasSigns(TrialGraph trial, HandOn hand)
    {
        DoorAnew(trial, hand);
        GraphNode Of(string node) => trial.Graph.Nodes.First(each => each.Key == node);
        Vector2 StopOf(string node) => hand.Canvas.Laid.Find(node)!.At + new Vector2(0, 13);
        // A click on the left end of a title sets a stop, and takes it away; it picks nothing.
        hand.To(StopOf("swing"));
        hand.Picture("graph-stop-offered");
        hand.Click(StopOf("swing"));
        Check.True(trial.Asked[^1] == "Stop swing" && Of("swing").Signs is [{ Kind: GraphSignKind.Stop }] && Picked(trial) == "", trial.Asked[^1]);
        hand.Click(StopOf("swing"));
        Check.Same(Of("swing").Signs.Count, 0);
        // Dragged there, the node goes along as by the rest of its title.
        var asked = trial.Asked.Count;
        hand.Drag(StopOf("swing"), StopOf("swing") + new Vector2(48, 96));
        Check.True(trial.Asked.Count == asked + 1 && At(trial, "swing") == new Vector2(1008, 132), At(trial, "swing").ToString());
        // Whoever takes no stops has none to click: there the title begins.
        DoorAnew(trial, hand);
        trial.TakesStops = false;
        hand.Click(StopOf("play"));
        Check.True(trial.Asked.Count == 0 && Picked(trial) == "play");

        // The others stand before the title, which makes room for them, and are told of by what they are.
        var title = hand.Canvas.Laid.Find("show")!.Size.X;
        trial.Graph = trial.Graph with
        {
            Nodes = [.. trial.Graph.Nodes.Select(static node => node.Key switch
            {
                "show" => node with { Signs = [new(GraphSignKind.Fault, "Nothing says whom it is shown to.")] },
                "play" => node with { Signs = [new(GraphSignKind.Warning, "The sound is not in the project any more."), new(GraphSignKind.Stop)] },
                "may" => node with { Signs = [new(GraphSignKind.Stop) { IsOff = true }] },
                _ => node,
            }), TrialGraph.Of("gone", "gone", 264, 420)],
        };
        hand.Frames();
        var show = hand.Canvas.Laid.Find("show")!;
        Check.True(show is { IsWrong: true, Signs.Length: 1 } && hand.Canvas.Laid.Find("play") is { IsWrong: false, Stop: not null, Signs: [{ Kind: GraphSignKind.Warning }] } && show.Size.X >= title);
        hand.Click(show.At + new Vector2(13, 13));
        Check.Same(trial.Asked[^1], "Fault show");
        hand.Picture("graph-signs");
        // Whole sentences are read where they stand: as wide as the node, on it where nothing is seen below, and never cut at a side.
        const string Long = "The sound is not in the project any more. Choose another, or put the file back where it was, so that somebody hears the door.";
        trial.Graph = trial.Graph with
        {
            Nodes = [.. trial.Graph.Nodes.Select(static node => node.Key == "play" ? node with { SmallTitle = "Place in 3D", Signs = [new(GraphSignKind.Warning, Long)], At = new(node.At.X, 620) } : node)],
        };
        hand.Frames();
        var play = hand.Canvas.Laid.Find("play")!;
        Check.True(play.SmallTitle.Length > 0 && play.TitleWidth > 0, play.SmallTitle);
        hand.Click(play.At + new Vector2(play.Size.X / 2, 13));
        hand.Picture("graph-words");
        var ui = hand.Shell.Ui;
        Check.True(ui.PlateHeight(Long, 200) > 3 * ui.PlateHeight("Gone", 200) && ui.PlateHeight(Long, 2000) == ui.PlateHeight("Gone", 200), $"{ui.PlateHeight(Long, 200)}");
        Box Its(float x, float y) => new() { X = x, Y = y, Width = 180, Height = 100 };
        (Vector2, bool) Stands(float x, float y, float held = 0) => GraphCanvas.PlaceOfWords(Its(x, y), new(200, 90), new(800, 600), held);
        Check.Same(string.Join(' ', Stands(40, 100), Stands(40, 450), Stands(700, 100), Stands(40, 380, 32), Stands(40, -20)),
            string.Join(' ', (new Vector2(40, 206), false), (new Vector2(40, 444), true), (new Vector2(600, 206), false), (new Vector2(40, 374), true), (new Vector2(40, 86), false)));
        Check.Same(GraphCanvas.PlaceOfWords(new() { X = 0, Y = 20, Width = 180, Height = 540 }, new(200, 90), new(800, 600), 0), (new Vector2(0, 510), false), "where neither has room it covers the node's end");

        // What nobody knows keeps its sockets, and can be joined and moved as any other.
        hand.To(hand.Title("gone"));
        hand.Picture("graph-unknown");
        hand.Drag(hand.Socket("gone", "done", true), hand.Socket("show", "go"));
        Check.Same(WiresOf(trial, "gone", "done"), "show.go");
    }

    /// <summary>Has only what wants to be drawn drawn, as the window's own loop does.</summary>
    private static void Rest(HandOn hand)
    {
        for (var turn = 0; turn < 50 && !hand.Shell.IsStill; turn++) hand.Shell.Turn();
    }

    private static void LightsUp(TrialGraph trial, HandOn hand)
    {
        DoorAnew(trial, hand, runs: true);
        var (shell, live) = (hand.Shell, trial.Live!);
        Rest(hand);
        Check.True(shell.IsStill, "nothing runs, and nothing is drawn");
        var frames = shell.FramesDrawn;

        // What ran lights up without the window being laid out, and all of it told at once is one frame.
        live.Ran("near");
        live.Took(TrialGraph.Wire("near", "then", "if", "go"));
        live.Ran("if", 3);
        shell.Turn();
        Check.Same((shell.FramesDrawn - frames, shell.Times.Last()!.Passes), (1L, 0), "frames, and how often it was laid out");
        var node = hand.Canvas.Laid.Find("near")!;
        float LitAt(Vector2 place)
        {
            var picture = Picture.Of(shell, "graph-lit");
            var (at, scale) = (hand.Canvas.InWindow(place), shell.Scale);
            var color = picture[(int)(at.X * scale), (int)(at.Y * scale)];
            return color.Y - color.X;
        }
        var (edge, onWire) = (new Vector2(node.At.X + 100, node.End.Y - 1.5f), hand.Canvas.Laid.Wires.First(static each => each.Wire.From.Socket == "then").Curve.At(0.5f));
        var (bright, wire) = (LitAt(edge), LitAt(onWire));
        Check.True(bright > 0.3f && wire > 0.3f, $"the edge {bright:0.00} and the wire {wire:0.00} are in the accent");

        // It stays as bright for a moment, fades, and is gone; then there is rest again.
        _seconds += 0.25 + 0.4;
        live.Ran("may");
        shell.Turn();
        var half = LitAt(edge);
        Check.True(half < bright - 0.1f && half > 0.1f, $"half faded: {half:0.00} of {bright:0.00}");
        _seconds += 2;
        Rest(hand);
        Check.True(MathF.Abs(LitAt(edge)) < 0.05f && MathF.Abs(LitAt(onWire)) < 0.05f, "faded");
        frames = shell.FramesDrawn;
        for (var turn = 0; turn < 10; turn++) shell.Turn();
        Check.True(shell.IsStill && shell.FramesDrawn == frames, "at rest again");

        // A node at which something waits is as bright all the while, which costs nothing, and fades once it goes on.
        live.WaitAt(["near"]);
        _seconds += 60;
        Rest(hand);
        frames = shell.FramesDrawn;
        for (var turn = 0; turn < 10; turn++) shell.Turn();
        Check.True(MathF.Abs(LitAt(edge) - bright) < 0.02f && shell.IsStill && shell.FramesDrawn == frames, "it stays lit, and nothing is drawn for that");
        live.WaitAt(["near"]);
        Check.True(shell.IsStill, "the same again is nothing new");
        live.WaitAt([]);
        shell.Turn();
        Check.True(MathF.Abs(LitAt(edge) - bright) < 0.02f, "as bright as it goes on");
        _seconds += 2;
        Check.True(SpinWait.SpinUntil(() => !shell.IsStill, 2000), "the window wakes by itself to have it fade");
        Rest(hand);
        Check.True(MathF.Abs(LitAt(edge)) < 0.05f, "faded again");

        // What runs ten times a second and more is always as bright, and that costs no more than a few frames.
        frames = shell.FramesDrawn;
        for (var tick = 0; tick < 20; tick++)
        {
            live.Ran("near", 6);
            _seconds += 0.1;
        }
        live.Ran("near", 6);
        hand.Frames(1);
        Check.True(MathF.Abs(LitAt(edge) - bright) < 0.02f, "it stays lit");
        // How often stands at its corner while it is pointed at.
        hand.To(hand.Title("near"));
        Check.True(live.RunsOf("near") is { Rate: > 55 and < 65, All: 127 }, live.RunsOf("near").ToString());
        hand.Picture("graph-rate");
        _seconds += 5;
        Check.Same(live.RunsOf("near").Rate, 0.0);

        // With nobody looking at it nothing is drawn for it.
        trial.Live = null;
        shell.Redraw();
        hand.Frames();
        Rest(hand);
        frames = shell.FramesDrawn;
        live.Ran("near");
        for (var turn = 0; turn < 5; turn++) shell.Turn();
        Check.Same(shell.FramesDrawn, frames, "it is no longer the one that is shown");
    }

    private static void TellsLastValues(TrialGraph trial, HandOn hand)
    {
        DoorAnew(trial, hand, runs: true);
        var (canvas, live, may) = (trial.Canvas, trial.Live!, new GraphEnd("may", "yes", true));
        // A wire that is pointed at has its value asked for, and shown.
        var wire = hand.Canvas.Laid.Wires.First(static each => each.Wire.From.Node == "may");
        hand.To(wire.Curve.At(0.5f));
        Check.Same(trial.Watched, "may.yes");
        hand.Picture("graph-no-value");
        live.Say(may, new("yes"));
        hand.Picture("graph-value");
        // Its plate stays while the pointer goes to it, and its eye keeps it in sight.
        var plate = canvas.InWindow(wire.Curve.At(0.5f)) + new Vector2(20, -14);
        hand.Shell.PointerMoved(plate.X, plate.Y);
        hand.Frames(2);
        Check.Same(trial.Watched, "may.yes");
        Vector2 Eye() => canvas.PlateSpots.Last(static each => each.Eye is not null).Eye!.Value;
        void ClickIn(Vector2 place)
        {
            hand.Shell.PointerMoved(place.X, place.Y);
            hand.Frames(1);
            hand.Press();
            hand.Release();
            hand.Frames();
        }
        ClickIn(Eye());
        Check.True(canvas.Keeps(may), "kept in sight");
        hand.Shell.PointerMoved(1, 1);
        hand.Frames();
        Check.True(trial.Watched == "may.yes" && canvas.PlateSpots.Count == 1, trial.Watched);
        // At an input it is what went out at the other end of its wire.
        hand.To(hand.Socket("may", "or"));
        Check.Same(trial.Watched, "has.yes may.yes");
        // A thing leads to itself, and a colour is seen.
        live.Say(new("near", "who", true), new("Player") { Thing = "8f0c", Icon = "Cube" });
        live.Say(may, new("#E8C84F") { Color = Color.Hex(0xE8C84F) });
        hand.To(hand.Socket("near", "who", true));
        hand.Picture("graph-values");
        var name = canvas.PlateSpots.Single(static each => each.Name is not null).Name!.Value;
        ClickIn(name);
        Check.Same(trial.Asked[^1], "show 8f0c");
        // It is remembered with the rest of the sight.
        Check.True(GraphSight.Of(canvas.Sight.ToString()).Kept.SetEquals([may]));
        ClickIn(canvas.PlateSpots[0].Eye!.Value);
        Check.True(!canvas.Keeps(may), "no longer kept");
        // How often a wire was taken is told where there is no value.
        live.Took(TrialGraph.Wire("if", "yes", "play", "go"), 12);
        hand.To(hand.Canvas.Laid.Wires.First(static each => each.Wire.From.Socket == "yes" && each.Wire.From.Node == "if").Curve.At(0.5f));
        hand.Picture("graph-taken");
        Check.Same(trial.Watched, "");
        // The menu of a wire has it too.
        hand.Click(wire.Curve.At(0.5f), button: MouseButton.Right);
        Check.True(hand.Shell.Ui.IsMenuOpen);
        hand.Picture("graph-keep-menu");
        hand.Key(Key.Escape);
    }

    private static void StandsStill(TrialGraph trial, HandOn hand)
    {
        DoorAnew(trial, hand, runs: true);
        var live = trial.Live!;
        var pressed = "";
        live.Say(new("may", "yes", true), new("yes"));
        live.Say(new("near", "who", true), new("Player"));
        live.Held = new("swing") { Buttons = [new("Go on", () => pressed += "on") { Icon = "PlayButton", Keys = "F5" }, new("Step", () => pressed += "step") { Icon = "ArrowRight", Keys = "F10" }] };
        Check.True(!hand.Shell.IsStill, "the window is drawn for it");
        hand.Picture("graph-held");
        // Its buttons stand below the node.
        using (hand.Shell.Ui.Scope(trial.Tab.Key))
        {
            var button = hand.Shell.Ui.BoxOf("held.1")!.Value;
            hand.Shell.PointerMoved(button.X + 10, button.Y + 8);
        }
        hand.Frames(1);
        hand.Press();
        hand.Release();
        hand.Frames();
        Check.Same(pressed, "step");
        live.Held = null;
        hand.Frames();
        using (hand.Shell.Ui.Scope(trial.Tab.Key)) Check.True(hand.Shell.Ui.BoxOf("held.1") is null, "it goes on");
    }

    private static void ChoosesAndWrites(TrialGraph trial, HandOn hand)
    {
        GraphField Of(string node, string input) => trial.Graph.Nodes.First(each => each.Key == node).Inputs.First(each => each.Name == input).Field!;
        DoorAnew(trial, hand);
        // A thing is asked for as a file is.
        hand.Click(hand.Field("swing", "what"));
        Check.Same(trial.Asked[^1], "choose swing.what");
        // One of many is found by its letters.
        trial.Canvas.Sight.Opened.Add("swing");
        hand.Shell.Redraw();
        hand.Frames();
        hand.Click(hand.Field("swing", "way"));
        Check.True(hand.Shell.Ui is { IsPopupOpen: true, IsTyping: true });
        hand.Type("spr");
        hand.Picture("graph-choice");
        hand.Key(Key.Enter);
        Check.True(Of("swing", "way") is GraphChoice { Value: "spring" } && !hand.Shell.Ui.IsPopupOpen, Of("swing", "way").ToString());
        trial.Canvas.Sight.Opened.Clear();
        // Several lines: Enter begins another, and going elsewhere takes them.
        hand.Click(hand.Field("show", "text"));
        hand.Picture("graph-lines");
        hand.Key(Key.End, Mods.Control);
        hand.Key(Key.Enter);
        hand.Type("Or knock.");
        hand.Click(new(500, 520));
        Check.True(Of("show", "text") is GraphText { Value: "It is locked.\nFind the key first.\nOr knock." }, Of("show", "text").ToString());
    }

    private static void MeasuresOneAlone(TrialGraph trial, HandOn hand)
    {
        DoorAnew(trial, hand);
        var before = hand.Canvas.Laid.Nodes.ToDictionary(static box => box.Node.Key);
        // A setting gives a node another exit: it alone is measured anew, and its wires go where they went.
        trial.Graph = trial.Graph with { Nodes = [.. trial.Graph.Nodes.Select(static node => node.Key == "if" ? node with { Outputs = [new("maybe", "Maybe", "run") { IsFlow = true }, .. node.Outputs] } : node)] };
        hand.Frames();
        foreach (var box in hand.Canvas.Laid.Nodes) Check.Same(ReferenceEquals(box, before[box.Node.Key]), box.Node.Key != "if", box.Node.Key);
        var wire = hand.Canvas.Laid.Wires.First(static each => each.Wire.From.Socket == "yes" && each.Wire.From.Node == "if");
        Check.Same(wire.FromRow, 2);
        // With the wire of what is no longer there, only the two that it joined are.
        before = hand.Canvas.Laid.Nodes.ToDictionary(static box => box.Node.Key);
        trial.Graph = trial.Graph with
        {
            Nodes = [.. trial.Graph.Nodes.Select(static node => node.Key == "if" ? node with { Outputs = [.. node.Outputs.Where(static each => each.Name != "no")] } : node)],
            Wires = [.. trial.Graph.Wires.Where(static each => each.From != new GraphEnd("if", "no", true))],
        };
        hand.Frames();
        Check.Same(string.Join(' ', hand.Canvas.Laid.Nodes.Where(box => !ReferenceEquals(box, before[box.Node.Key])).Select(static box => box.Node.Key)), "if show");
    }

    private static void IsSeenAsADoor(TrialGraph trial, HandOn hand, string theme)
    {
        hand.Shell.Settings.Set(hand.Shell.Settings.Of<string>(Looks.ThemeSetting), "fluxion." + theme, SettingPlace.User);
        DoorAnew(trial, hand, runs: true);
        var live = trial.Live!;
        foreach (var node in (string[])["near", "if", "play"]) live.Ran(node);
        foreach (var wire in (GraphWire[])[TrialGraph.Wire("near", "then", "if", "go"), TrialGraph.Wire("may", "yes", "if", "true"), TrialGraph.Wire("if", "yes", "play", "go"), TrialGraph.Wire("play", "done", "swing", "go")]) live.Took(wire);
        live.Say(new("may", "yes", true), new("yes"));
        trial.Press("play", GraphSignKind.Stop);
        hand.To(hand.Canvas.Laid.Wires.First(static each => each.Wire.From.Node == "may").Curve.At(0.5f));
        hand.Picture("graph-door-" + theme);
        Check.Same(trial.Watched, "may.yes", "what is pointed at stays so when the graph becomes another below the pointer");
    }

    /// <summary>What it costs that much of a large graph lights up in each frame.</summary>
    private static void LightsManyQuickly(TrialGraph trial, HandOn hand)
    {
        const int Nodes = 2000, Lit = 200, Down = 40, Rounds = 60, First = 200;
        var nodes = Enumerable.Range(0, Nodes).Select(static index => TrialGraph.Of(index % 3 == 0 ? "if" : "show", "n" + index, index / Down * 300, index % Down * 200)).ToArray();
        GraphWire[] wires = [.. Enumerable.Range(0, Nodes - Down).Select(index => TrialGraph.Wire("n" + index, nodes[index].Title == "If" ? "yes" : "done", "n" + (index + Down), "go"))];
        trial.Graph = new(nodes, wires, []);
        trial.Live = new();
        hand.Shell.PointerMoved(1, 1);
        trial.Canvas.Frame(all: true);
        hand.Frames();
        // Before anything is measured the code is made as quick as it gets.
        for (var round = 0; round < First; round++)
        {
            Light(round);
            hand.Shell.Turn();
        }
        var all = Costs(11);
        Thread.Sleep(1200);
        var far = Costs(0);
        trial.Canvas.Sight.Frame(new(0, 0), new(2600, 1500), new(1500, 900));
        hand.Shell.Redraw();
        hand.Frames();
        var near = Costs(0);
        hand.Picture("graph-many-lit");
        Console.WriteLine($"  {Lit} of {Nodes} nodes and as many wires lit each frame (least and middle, ms, of the window's thread; and all of the frame): seen whole {Said(far)}, near {Said(near)}; others each frame, so that all are lit {Said(all)}");
        static string Said((double Least, double Middle, double Frame) cost) => $"{cost.Least:0.00}/{cost.Middle:0.00} ({cost.Frame:0.0})";
        // By the quickest, as another program may take the processor in the middle of any.
        const double Most = 2;
        Check.True(far.Least < Most && near.Least < Most && all.Least < Most, $"lighting takes {far.Least:0.00} ms seen whole, {near.Least:0.00} ms near and {all.Least:0.00} ms with all lit");

        void Light(int from)
        {
            for (var index = 0; index < Lit; index++)
            {
                var which = (index * 7 + from) % (Nodes - Down);
                trial.Live!.Ran(nodes[which].Key);
                trial.Live.Took(wires[which]);
            }
        }

        (double Least, double Middle, double Frame) Costs(int step)
        {
            var (lighting, whole) = (new List<double>(), new List<double>());
            for (var round = 0; round < Rounds; round++)
            {
                var clock = Stopwatch.StartNew();
                Light(round * step);
                // Something is another in each frame, else none would be drawn while the same are lit.
                trial.Live!.Say(new("n0", "yes", true), new($"{round}"));
                var told = clock.Elapsed.TotalMilliseconds;
                hand.Shell.Turn();
                var last = hand.Shell.Times.Last()!;
                Check.Same(last.Passes, 0);
                lighting.Add(told + 1000 * last.Parts.Where(static part => part.Kind == Timing.TimedKind.Own).Sum(static part => part.Seconds));
                whole.Add(clock.Elapsed.TotalMilliseconds);
            }
            lighting.Sort();
            whole.Sort();
            return (lighting[0], lighting[Rounds / 2], whole[Rounds / 2]);
        }
    }
}
