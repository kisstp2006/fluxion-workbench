// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text.Json;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Graphs;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>A graph of no use, whose nodes and wires do what they are told, with all its steps kept.</summary>
sealed class TrialGraph(Shell shell) : Panel, IGraphHost, IShowsGraph
{
    private GraphCanvas? _canvas;
    private bool _goesOn;

    public GraphCanvas Canvas => _canvas ??= new(shell, this, new());
    GraphCanvas? IShowsGraph.Canvas => Canvas;
    public GraphModel Graph { get; set; } = GraphModel.Empty;
    /// <summary>What was asked for, one line for each time.</summary>
    public List<string> Asked { get; } = [];
    public List<GraphModel> Steps { get; } = [];
    public PictureId Picture { get; set; }
    public GraphLive? Live { get; set; }
    public GraphWalk? Walk { get; set; }
    public bool TakesStops { get; set; }
    /// <summary>The values that were looked at last.</summary>
    public string Watched { get; private set; } = "";

    public override string Title => "Graph";
    public override string? Icon => "Branch";
    public override IReadOnlyList<string> KeyPlaces => [GraphCanvas.KeyPlace];
    public override void Draw(PanelUi ui) => Canvas.Draw(ui);
    public override bool Handle(in PanelInput input) => Canvas.Handle(input);

    public GraphFit Fits(GraphEnd output, GraphEnd input)
    {
        if (Card(output.Node) is { } begin) return Card(input.Node) is { } goal && begin.Family != "exit" && goal.Family is not ("entry" or "any") && (begin != goal || begin.Family == "state") ? GraphFit.Yes : GraphFit.No;
        if (output.Node == input.Node) return GraphFit.No;
        var (from, to) = (TypeOf(output), TypeOf(input));
        if (from == "run" || to == "run") return from == to ? GraphFit.Yes : GraphFit.No;
        return from == to || from == "number" && to != "surface" ? GraphFit.Yes : from == "colour" && to == "number" ? GraphFit.WithHelp : GraphFit.No;
    }

    private GraphNode? Card(string key) => Graph.Nodes.FirstOrDefault(node => node.Key == key) is { Card: not null } card ? card : null;

    private string TypeOf(GraphEnd end) => SocketOf(end).Type;

    private GraphSocket SocketOf(GraphEnd end)
    {
        var node = Graph.Nodes.First(node => node.Key == end.Node);
        return (end.IsOutput ? node.Outputs : node.Inputs).First(socket => socket.Name == end.Socket);
    }

    /// <summary>The wires with one more, and without the one that has to go for it.</summary>
    private GraphModel Joined(GraphEnd from, GraphEnd to) =>
        Graph with { Wires = [.. Graph.Wires.Where(wire => SocketOf(from).IsFlow ? wire.From != from : wire.To != to), new(from, to)] };

    public void Do(IReadOnlyList<GraphChange> changes, bool goesOn = false)
    {
        if (!_goesOn) Steps.Add(Graph);
        _goesOn = goesOn;
        Asked.Add(string.Join(", ", changes.Select(static change => change.GetType().Name)));
        // Many that are moved are moved in one go.
        var moves = changes.OfType<GraphChange.Move>().ToDictionary(static move => move.Node, static move => move.At);
        if (moves.Count > 0) Graph = Graph with { IsUnplaced = false, Nodes = [.. Graph.Nodes.Select(node => moves.TryGetValue(node.Key, out var at) ? node with { At = at } : node)] };
        foreach (var change in changes.Where(static change => change is not GraphChange.Move)) Graph = After(change) with { IsUnplaced = Graph.IsUnplaced && !changes.Any(static each => each is GraphChange.Move or GraphChange.Add) };
    }

    public void EndStep() => _goesOn = false;

    public void TakeBack()
    {
        Graph = Steps[^1];
        Steps.RemoveAt(Steps.Count - 1);
    }

    private GraphModel After(GraphChange change)
    {
        switch (change)
        {
            case GraphChange.Join join when Card(join.From.Node) is not null: return Graph with { Wires = [.. Graph.Wires, new(join.From with { Socket = "new" + Graph.Wires.Count }, join.To)] };
            case GraphChange.Lead lead: return Graph with { Wires = [.. Graph.Wires.Select(wire => wire == lead.Arrow ? wire with { From = lead.From, To = lead.To } : wire)] };
            case GraphChange.Join join: return Joined(join.From, join.To);
            case GraphChange.Cut cut: return Graph with { Wires = [.. Graph.Wires.Where(wire => wire != cut.Wire)] };
            case GraphChange.Give give: return With(give.Node, node => node with { Inputs = [.. node.Inputs.Select(input => input.Name == give.Input ? input with { Field = give.Value } : input)] });
            case GraphChange.Name name: return With(name.Node, node => node with { Title = name.Title });
            case GraphChange.Note note: return With(note.Node, node => node with { Note = note.Words });
            case GraphChange.Remove { Joins: true } remove:
                foreach (var key in remove.Nodes)
                {
                    var gone = Graph.Nodes.First(node => node.Key == key);
                    var (into, outOf) = (Graph.Wires.Where(wire => wire.To.Node == key).ToArray(), Graph.Wires.Where(wire => wire.From.Node == key).ToArray());
                    foreach (var last in outOf)
                        foreach (var first in into)
                            if (SocketOf(first.From).IsFlow == SocketOf(last.To).IsFlow && Fits(first.From, last.To) == GraphFit.Yes && Graph.Wires.Contains(first)) Graph = Joined(first.From, last.To);
                }
                return After(remove with { Joins = false });
            case GraphChange.Remove remove:
                return new([.. Graph.Nodes.Where(node => !remove.Nodes.Contains(node.Key))], [.. Graph.Wires.Where(wire => !remove.Nodes.Contains(wire.From.Node) && !remove.Nodes.Contains(wire.To.Node))], [.. Graph.Groups.Where(group => !remove.Groups.Contains(group.Key))]);
            case GraphChange.Add add:
                var made = ((GraphNode)add.Offer.Of!) with { Key = "made" + Graph.Nodes.Count, At = add.At };
                Graph = Graph with { Nodes = [.. Graph.Nodes, made] };
                if (made.Card is not null) return add.Wire is { } begin ? After(new GraphChange.Join(begin, new(made.Key, "", false))) : Graph;
                var wired = add.Wire is not { } end ? null
                    : end.IsOutput ? made.Inputs.Select(input => new GraphWire(end, new(made.Key, input.Name, false))).FirstOrDefault(wire => Fits(wire.From, wire.To) == GraphFit.Yes) is { From.Node: not null } to ? to : (GraphWire?)null
                    : new(new(made.Key, made.Outputs[0].Name, true), end);
                if (add.Onto is { } onto) Graph = Graph with { Wires = [.. Graph.Wires.Where(each => each.To != onto), new(new(made.Key, made.Outputs[0].Name, true), onto)] };
                return wired is { } wire ? Joined(wire.From, wire.To) : Graph;
            case GraphChange.Bend bend:
                var bent = SocketOf(bend.Wire.From);
                var dot = new GraphNode("bend" + Graph.Nodes.Count, "", bend.At) { IsBend = true, Inputs = [bent with { Name = "in", Title = "" }], Outputs = [bent with { Name = "out", Title = "" }] };
                return Graph with { Nodes = [.. Graph.Nodes, dot], Wires = [.. Graph.Wires.Where(each => each != bend.Wire), new(bend.Wire.From, new(dot.Key, "in", false)), new(new(dot.Key, "out", true), bend.Wire.To)] };
            case GraphChange.SetGroup { Group: var group }:
                return Graph with { Groups = group.Key.Length == 0 ? [.. Graph.Groups, group with { Key = "group" + Graph.Groups.Count }] : [.. Graph.Groups.Select(each => each.Key == group.Key ? group : each)] };
            case GraphChange.Paste paste:
                var keys = JsonSerializer.Deserialize<string[]>(paste.Copy[CopyMark.Length..])!;
                var copied = Graph.Nodes.Where(node => keys.Contains(node.Key)).ToArray();
                var least = copied.Aggregate(new Vector2(float.MaxValue), static (before, node) => Vector2.Min(before, node.At));
                return Graph with { Nodes = [.. Graph.Nodes, .. copied.Select((node, index) => node with { Key = $"copy{Graph.Nodes.Count + index}", At = node.At - least + paste.At })] };
            default: throw new NotSupportedException(change.ToString());
        }
    }

    private GraphModel With(string key, Func<GraphNode, GraphNode> changed) => Graph with { Nodes = [.. Graph.Nodes.Select(node => node.Key == key ? changed(node) : node)] };

    private const string CopyMark = "trial graph:";
    public string? Copy(IReadOnlyCollection<string> nodes, IReadOnlyCollection<string> groups) => CopyMark + JsonSerializer.Serialize(nodes.ToArray());
    public bool IsCopy(string text) => text.StartsWith(CopyMark, StringComparison.Ordinal);

    public IReadOnlyList<GraphOffer> Offers(GraphEnd? wire, GraphEnd? onto = null) => wire is { } begin && Card(begin.Node) is not null ? [new("state", "State") { Icon = "Play", Family = "state", Of = State("made", "State", 0, 0) }] : [.. Kinds.Where(kind => wire is not { } end || FitsAny(kind, end))
        .Select(static kind => new GraphOffer(kind.Key, kind.Title) { Group = kind.Family, Family = kind.Family, Icon = kind.Icon, IsEveryday = kind.Key is "mix" or "picture", OtherNames = kind.Key == "mix" ? ["Lerp", "Blend"] : [], Help = kind.Help, Of = kind })];

    private bool FitsAny(GraphNode kind, GraphEnd end) => end.IsOutput
        ? kind.Inputs.Any(input => input.Type == TypeOf(end) || TypeOf(end) == "number" && input.Type != "surface")
        : kind.Outputs.Any(output => output.Type == TypeOf(end) || output.Type == "number" && TypeOf(end) != "surface");

    public IReadOnlyList<GraphOffer> OffersOf(string typed, GraphEnd? wire) => double.TryParse(typed, System.Globalization.CultureInfo.InvariantCulture, out var number)
        ? [new("number", typed) { Icon = "Hash", Family = "value", Of = Kinds[2] with { Inputs = [new("value", "Value", "number") { Field = new GraphNumber(number), HasNoSocket = true }] } }] : [];

    public IReadOnlyList<MenuItem> WaysBetween(GraphEnd output, GraphEnd input) => [new("Take its brightness", () => Asked.Add("brightness")), new("Take its red", () => Asked.Add("red"))];

    public PictureId PictureOf(string node, out Box part)
    {
        part = new() { Width = 1, Height = 1 };
        return Picture;
    }

    public void Choose(string node, string input) => Asked.Add($"choose {node}.{input}");
    public void Open(string node) => Asked.Add($"open {node}");
    public void OpenThing(string thing) => Asked.Add($"show {thing}");
    public void Watch(IReadOnlyCollection<GraphEnd> ends) => Watched = string.Join(' ', ends.Select(static end => $"{end.Node}.{end.Socket}").Order());

    public void Press(string node, GraphSignKind sign)
    {
        Asked.Add($"{sign} {node}");
        if (sign == GraphSignKind.Stop) Graph = With(node, static each => each with { Signs = each.Signs.Any(static sign => sign.Kind == GraphSignKind.Stop) ? [.. each.Signs.Where(static sign => sign.Kind != GraphSignKind.Stop)] : [.. each.Signs, new(GraphSignKind.Stop)] });
    }

    // ---- What there is

    private static readonly NumberLook Share = new() { Least = 0, Most = 1 };

    public static IReadOnlyList<GraphNode> Kinds { get; } =
    [
        new("mix", "Mix", default)
        {
            Family = "mixing", Icon = "Venn", HasPicture = true, Help = "One where the share is 0, the other where it is 1.",
            Inputs = [new("bg", "First", "colour") { Field = new GraphColor(Color.Hex(0x2B4A1E)) }, new("fg", "Second", "colour") { Field = new GraphColor(Color.Hex(0x8FA04A)) }, new("mix", "Share", "number") { Field = new GraphNumber(0.5) { Look = Share }, Help = "How much of the second." }],
            Outputs = [new("out", "Colour", "colour")],
        },
        new("picture", "Picture", default)
        {
            Family = "picture", Icon = "Picture", HasPicture = true,
            Inputs = [new("file", "File", "text") { Field = new GraphAsset("Moss.png") { Icon = "Picture" }, HasNoSocket = true }, new("times", "Repeats", "vector2") { Field = new GraphNumbers([4, 4]) }, new("smooth", "Smooth", "yes-no") { Field = new GraphTick(true) }],
            Outputs = [new("out", "Colour", "colour"), new("r", "Red", "number")],
        },
        new("number", "Number", default) { Family = "value", Icon = "Hash", Inputs = [new("value", "Value", "number") { Field = new GraphNumber(0.35), HasNoSocket = true }], Outputs = [new("out", "Number", "number")] },
        new("noise", "Cloudy noise", default)
        {
            Family = "noise", Icon = "Cloud", HasPicture = true,
            Inputs = [new("size", "Size", "number") { Field = new GraphNumber(6.5) { Look = new() { Unit = "m" } } }, new("kind", "Kind", "text") { Field = new GraphChoice("soft", [("soft", "Soft"), ("cells", "Cells")]), HasNoSocket = true }, new("octaves", "Finer layers", "whole") { Field = new GraphNumber(3) { Look = new() { Step = 1, Least = 1, Most = 8 } } },
                new("turn", "Turned by", "number") { Field = new GraphNumber(0) { Look = new() { Unit = "°" } }, IsSeldom = true }, new("seed", "Chance", "whole") { Field = new GraphNumber(0) { Look = new() { Step = 1 } }, IsSeldom = true }],
            Outputs = [new("out", "Number", "number")],
        },
        new("surface", "Surface", default)
        {
            Family = "surface", Icon = "Circle",
            Inputs = [new("colour", "Colour", "colour") { Field = new GraphColor(Color.White) }, new("roughness", "Roughness", "number") { Field = new GraphNumber(0.6) { Look = Share } }, new("metal", "Metal", "number") { From = "Wet part" }, new("normal", "Bumps", "vector"), new("name", "Name", "text") { Field = new GraphText("Moss"), HasNoSocket = true },
                new("coat", "Coat", "number") { Field = new GraphNumber(0), IsSeldom = true }],
            Outputs = [new("out", "Surface", "surface")],
        },
    ];

    public static GraphNode Of(string kind, string key, float x, float y) => Kinds.Concat(DoorKinds).First(each => each.Key == kind) with { Key = key, At = new(x, y) };

    private static readonly GraphSocket Go = new("go", "Go", "run") { IsFlow = true }, Done = new("done", "Done", "run") { IsFlow = true };

    /// <summary>What the script of a door is made of.</summary>
    private static IReadOnlyList<GraphNode> DoorKinds { get; } =
    [
        new("near", "When someone comes near", default)
        {
            Family = "event", Icon = "Enter", Outputs = [Done with { Name = "then", Title = "Then" }, new("who", "Who", "thing")],
            Inputs = [new("distance", "Distance", "number") { Field = new GraphNumber(2) { Look = new() { Unit = "m" } } }],
        },
        new("if", "If", default)
        {
            Family = "flow", Icon = "Split", Help = "Goes one way or the other.",
            Inputs = [Go, new("true", "Is true", "truth") { Field = new GraphTick(true) }], Outputs = [Done with { Name = "yes", Title = "Yes" }, Done with { Name = "no", Title = "No" }],
        },
        new("needs", "Needs a key", default) { Family = "variable", Icon = "Lock", Outputs = [new("value", "Needs a key", "truth")] },
        new("has", "Has the key", default)
        {
            Family = "variable", Icon = "User", Outputs = [new("yes", "Yes", "truth")],
            Inputs = [new("who", "Who", "thing") { Field = new GraphThing("This thing") }, new("key", "Key", "text") { Field = new GraphText("Café key"), HasNoSocket = true }],
        },
        new("may", "May open", default) { Family = "logic", Icon = "Venn", Outputs = [new("yes", "Yes", "truth")], Inputs = [new("not", "Not needed", "truth") { Field = new GraphTick(false) }, new("or", "Or has it", "truth") { Field = new GraphTick(false) }] },
        new("play", "Play a sound", default)
        {
            Family = "call", Icon = "VolumeHigh", Outputs = [Done],
            Inputs = [Go, new("sound", "Sound", "asset") { Field = new GraphAsset("Creak") }, new("at", "At", "thing") { Field = new GraphThing("Hinge") }],
        },
        new("swing", "Swing to", default)
        {
            Family = "call", Icon = "Refresh", Outputs = [Done],
            Inputs = [Go, new("what", "What", "thing") { Field = new GraphThing("Hinge") }, new("angle", "Angle", "vector") { Field = new GraphNumber(95) { Look = new() { Unit = "°" } } }, new("time", "Time", "number") { Field = new GraphNumber(0.8) { Look = new() { Unit = "s" } } },
                new("way", "How", "text") { Field = new GraphChoice("soft", [("soft", "Softly"), ("even", "Evenly"), ("bounce", "With a bounce"), ("spring", "As on a spring")]) { HasSearch = true }, HasNoSocket = true, IsSeldom = true }],
        },
        new("show", "Show a text", default)
        {
            Family = "call", Icon = "Message", Outputs = [Done],
            Inputs = [Go, new("text", "Text", "text") { Field = new GraphText("It is locked.\nFind the key first.") { IsLong = true } }, new("for", "For", "number") { Field = new GraphNumber(2) { Look = new() { Unit = "s" } } }],
        },
        new("gone", "weather.rain", default) { IsUnknown = true, Icon = "QuestionCircle", Inputs = [Go, new("much", "much", "number") { Field = new GraphWords("0.4") }], Outputs = [Done] },
    ];

    /// <summary>A door that opens for who has the key, and says so to others.</summary>
    public static GraphModel Door() => new(
        [Of("near", "near", 0, 0), Of("if", "if", 456, 0), Of("needs", "needs", 0, 204), Of("has", "has", 0, 300), Of("may", "may", 264, 228), Of("play", "play", 744, 12), Of("swing", "swing", 960, 36), Of("show", "show", 744, 336)],
        [Wire("near", "then", "if", "go"), Wire("near", "who", "has", "who"), Wire("needs", "value", "may", "not"), Wire("has", "yes", "may", "or"), Wire("may", "yes", "if", "true"), Wire("if", "yes", "play", "go"), Wire("play", "done", "swing", "go"), Wire("if", "no", "show", "go")],
        [new("open", "Open the door", new(720, -36), new(444, 276)) { Tint = Color.Hex(0x3A78B8) }]);

    public static GraphWire Wire(string from, string output, string to, string input) => new(new(from, output, true), new(to, input, false));

    public static GraphNode State(string key, string title, float x, float y, string? words = null) => new(key, title, new(x, y)) { Family = "state", Icon = "Play", Card = new(words) };
    private static GraphNode Pill(string key, string title, float x, float y) => new(key, title, new(x, y)) { Family = key, Card = new() { IsPill = true } };
    public static GraphWire Arrow(string from, string to, string name, string words) => new(new(from, name, true), new(to, "", false)) { Words = words };

    /// <summary>How somebody stands, moves, jumps and swims.</summary>
    public static GraphModel Machine() => new(
        [
            Pill("any", "Any state", 0, 0), Pill("entry", "Entry", 0, 168), State("idle", "Idle", 264, 156, "stand · loops") with { Card = new("stand · loops") { Mark = "Default" } },
            State("move", "Move", 660, 156, "1D blend by speed · 3 clips") with { Family = "blend", Icon = "Venn" }, State("jump", "Jump", 660, 0, "jump · once"), State("land", "Land", 264, 324, "land · once"),
            State("swim", "Swim", 660, 348, "machine · 4 states") with { Family = "machine", Icon = "Branch", Fault = "Its clip is not there." }, Pill("exit", "Exit", 996, 168),
        ],
        [
            Arrow("any", "jump", "0", "jump"), Arrow("entry", "idle", "0", ""), Arrow("idle", "move", "0", "speed > 0.1"), Arrow("move", "idle", "0", "speed < 0.1"), Arrow("jump", "move", "0", "at the end"),
            Arrow("jump", "land", "0", "grounded"), Arrow("land", "idle", "0", "at 80 %"), Arrow("move", "swim", "0", "in_water"), Arrow("swim", "move", "0", "in_water is not") with { IsOff = true },
            Arrow("move", "exit", "0", "gone") with { IsWrong = true }, Arrow("land", "land", "1", "again"),
        ], []);

    /// <summary>Two pictures mixed by noise, on a surface.</summary>
    public static GraphModel Moss() => new(
        [Of("picture", "moss", 0, 0), Of("picture", "bark", 0, 288), Of("noise", "clouds", 0, 612), Of("mix", "mixed", 312, 144), Of("number", "rough", 312, 432), Of("surface", "end", 624, 192)],
        [Wire("moss", "out", "mixed", "bg"), Wire("bark", "out", "mixed", "fg"), Wire("clouds", "out", "mixed", "mix"), Wire("mixed", "out", "end", "colour"), Wire("rough", "out", "end", "roughness")],
        [new("trees", "What it is made of", new(-24, -48), new(252, 612))]);
}
