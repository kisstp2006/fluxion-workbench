// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

/// <summary>A graph as it is shown. It never changes: whoever has it makes another, in which all that is as it was are the same objects, so that only
/// the rest is measured anew.</summary>
public sealed record GraphModel(IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphWire> Wires, IReadOnlyList<GraphGroup> Groups)
{
    public static GraphModel Empty { get; } = new([], [], []);

    /// <summary>Nobody has said yet where its nodes lie, as in a file that a program wrote: they are arranged until somebody moves one.</summary>
    public bool IsUnplaced { get; init; }
}

/// <param name="Key">What it is called by in the graph; no other node has it.</param>
/// <param name="At">Its upper left, in units of the sheet.</param>
public sealed record GraphNode(string Key, string Title, Vector2 At)
{
    /// <summary>What stands small after its title, as the part that a value it sets is of.</summary>
    public string? SmallTitle { get; init; }
    /// <summary>What it is a kind of, as <c>mixing</c>: the theme has a colour for it, <c>graph.family.mixing</c>.</summary>
    public string Family { get; init; } = GraphLook.OtherFamily;
    public string? Icon { get; init; }
    public IReadOnlyList<GraphSocket> Inputs { get; init; } = [];
    public IReadOnlyList<GraphSocket> Outputs { get; init; } = [];
    /// <summary>A small picture of what comes out of it stands under its title: <see cref="IGraphHost.PictureOf"/> has it.</summary>
    public bool HasPicture { get; init; }
    /// <summary>What it is for, told when its title is pointed at.</summary>
    public string? Help { get; init; }
    /// <summary>What somebody wrote about it.</summary>
    public string? Note { get; init; }
    /// <summary>What is wrong with it, in one sentence.</summary>
    public string? Fault { get; init; }
    /// <summary>What comes out of it is what the preview shows.</summary>
    public bool IsWatched { get; init; }
    /// <summary>Only a bend of a wire: it has one input and one output.</summary>
    public bool IsBend { get; init; }
    /// <summary>What stands before its title: each sign can be clicked, which <see cref="IGraphHost.Press"/> is told.</summary>
    public IReadOnlyList<GraphSign> Signs { get; init; } = [];
    /// <summary>Nobody knows what it is, as while its plugin is off: it is grey, and has the sockets that its file says.</summary>
    public bool IsUnknown { get; init; }
    /// <summary>It has neither sockets nor fields: arrows go from its edge to the edges of others, as between the states of a machine.</summary>
    public GraphCard? Card { get; init; }
}

/// <summary>How a node looks that arrows go to and from.</summary>
/// <param name="Words">What stands small under its title.</param>
public sealed record GraphCard(string? Words = null)
{
    /// <summary>What stands small at the right of its title.</summary>
    public string? Mark { get; init; }
    /// <summary>It is no more than its title on the colour of its family, as where a machine is come into and where it is left.</summary>
    public bool IsPill { get; init; }
}

/// <summary>A sign before the title of a node.</summary>
/// <param name="Words">What it says, told while the node is pointed at or picked.</param>
public sealed record GraphSign(GraphSignKind Kind, string? Words = null)
{
    /// <summary>It is there and does nothing now, as a stop that was switched off: it is drawn hollow.</summary>
    public bool IsOff { get; init; }
}

public enum GraphSignKind
{
    /// <summary>What runs stops here.</summary>
    Stop,
    Warning,
    /// <summary>The node cannot run: its edge says so too.</summary>
    Fault,
}

/// <summary>Where a wire can end.</summary>
/// <param name="Name">What it is called by in its node, among its inputs or its outputs.</param>
/// <param name="Type">What goes through it, as <c>number</c>: the theme has a colour for it, <c>graph.type.number</c>.</param>
public sealed record GraphSocket(string Name, string Title, string Type)
{
    /// <summary>What an input is while no wire comes to it, shown and changed on the node; null where there is nothing to give.</summary>
    public GraphField? Field { get; init; }
    /// <summary>It is as it usually is, and is rarely wanted: it is under "More" until that is opened, or a wire comes to it.</summary>
    public bool IsSeldom { get; init; }
    /// <summary>The name of what it is taken from without a wire, as a value of the whole graph.</summary>
    public string? From { get; init; }
    public string? Help { get; init; }
    /// <summary>No wire can end here; it has only its field.</summary>
    public bool HasNoSocket { get; init; }
    /// <summary>What runs goes through it, and no value: one wire goes out of an output and as many as one likes come to an input, where for values it is the other way round.</summary>
    public bool IsFlow { get; init; }
}

/// <summary>What an input is while no wire comes to it.</summary>
public abstract record GraphField;

public sealed record GraphNumber(double Value) : GraphField
{
    public NumberLook Look { get; init; }
}

/// <summary>Two to four numbers beside each other.</summary>
public sealed record GraphNumbers(IReadOnlyList<double> Values) : GraphField
{
    public NumberLook Look { get; init; }

    internal GraphNumbers With(int part, double value) => this with { Values = [.. Values.Select((each, index) => index == part ? value : each)] };
}

public sealed record GraphColor(Color Value) : GraphField
{
    public bool HasAlpha { get; init; }
}

public sealed record GraphChoice(string Value, IReadOnlyList<(string Value, string Title)> Choices) : GraphField
{
    /// <summary>There are many: its list has a field to look for one in.</summary>
    public bool HasSearch { get; init; }
}

public sealed record GraphTick(bool Value) : GraphField;

public sealed record GraphText(string Value) : GraphField
{
    /// <summary>It may have several lines: the first is seen on the node, and all while it is typed in.</summary>
    public bool IsLong { get; init; }
}

/// <summary>Something that is chosen elsewhere: a click asks <see cref="IGraphHost.Choose"/>.</summary>
/// <param name="Title">Its name; null while there is none.</param>
public abstract record GraphChosen(string? Title) : GraphField
{
    public string? Icon { get; init; }
    public bool IsMissing { get; init; }
}

/// <summary>A file of the project.</summary>
public sealed record GraphAsset(string? Title) : GraphChosen(Title);

/// <summary>A thing of a scene, or what stands for one, as "this thing".</summary>
public sealed record GraphThing : GraphChosen
{
    public GraphThing(string? title) : base(title) => Icon = "Cube";
}

/// <summary>Words that cannot be changed here.</summary>
public sealed record GraphWords(string Words) : GraphField;

/// <summary>One end of a wire.</summary>
public readonly record struct GraphEnd(string Node, string Socket, bool IsOutput);

/// <summary>A wire from an output to an input, or an arrow from a card to a card. There may be several arrows between the same two: the names of their sockets tell them apart.</summary>
/// <param name="From">An output.</param>
/// <param name="To">An input.</param>
public readonly record struct GraphWire(GraphEnd From, GraphEnd To)
{
    /// <summary>What comes through it does not fit: it is drawn broken.</summary>
    public bool IsWrong { get; init; }
    /// <summary>What stands beside an arrow.</summary>
    public string? Words { get; init; }
    /// <summary>An arrow that is there and that nothing goes along now: it is drawn faintly.</summary>
    public bool IsOff { get; init; }
}

/// <summary>A tinted part of the sheet with a title. What lies in it goes with it.</summary>
public sealed record GraphGroup(string Key, string Title, Vector2 At, Vector2 Size)
{
    /// <summary>Its colour; the theme's for groups where nobody chose one.</summary>
    public Color? Tint { get; init; }
}

/// <summary>Whether a wire can go from an output to an input.</summary>
public enum GraphFit
{
    No,
    /// <summary>With something between, or with one of the two changed: <see cref="IGraphHost.WaysBetween"/> has the ways.</summary>
    WithHelp,
    Yes,
}

/// <summary>Something that can be put on the sheet.</summary>
/// <param name="Id">What it is remembered by among those taken last.</param>
/// <param name="Title">What it is found by.</param>
public sealed record GraphOffer(string Id, string Title)
{
    /// <summary>Its title in another language, by which it is found as by its own.</summary>
    public string? OtherTitle { get; init; }
    public string? Group { get; init; }
    /// <summary>What its group is called too, as in another language: it is found by that as by its group.</summary>
    public string? OtherGroup { get; init; }
    public string? Icon { get; init; }
    public string Family { get; init; } = GraphLook.OtherFamily;
    public string? Help { get; init; }
    /// <summary>What tells it from another of the same title, said in place of its group.</summary>
    public string? Note { get; init; }
    /// <summary>What must be turned on before it can be used, as a plugin that the game has not: it is shown dim, behind all that is there.</summary>
    public string? Lacks { get; init; }
    /// <summary>What else people call it, as "lerp", in the language of its title.</summary>
    public IReadOnlyList<string> OtherNames { get; init; } = [];
    /// <summary>What else it is called in the language of its other title: found by one of these it stands behind all that the language of its title has.</summary>
    public IReadOnlyList<string> NamesElsewhere { get; init; } = [];
    /// <summary>It is a value of something, as a field of a component is: what does something goes before it, unless all of its title is typed.</summary>
    public bool IsValue { get; init; }
    /// <summary>It is shown before anything is typed.</summary>
    public bool IsEveryday { get; init; }
    /// <summary>It is for another kind of thing than the graph, as one in space is in a flat game: it stands behind all others that are called so.</summary>
    public bool IsForOthers { get; init; }
    /// <summary>What whoever made the offer knows it by.</summary>
    public object? Of { get; init; }
}

/// <summary>Something done to a graph. Several that are done at once are one step.</summary>
public abstract record GraphChange
{
    private GraphChange() { }

    public sealed record Move(string Node, Vector2 At) : GraphChange;
    /// <summary>A wire; one that came to the input before is gone, or for what runs (<see cref="GraphSocket.IsFlow"/>) one that went out of the output before.</summary>
    public sealed record Join(GraphEnd From, GraphEnd To) : GraphChange;
    public sealed record Cut(GraphWire Wire) : GraphChange;
    /// <summary>An arrow goes from or to another card; all else of it stays as it is.</summary>
    public sealed record Lead(GraphWire Arrow, GraphEnd From, GraphEnd To) : GraphChange;
    public sealed record Give(string Node, string Input, GraphField Value) : GraphChange;
    /// <param name="Joins">What came to each and what went on from it is joined, where it fits.</param>
    public sealed record Remove(IReadOnlyList<string> Nodes, IReadOnlyList<string> Groups, bool Joins = false) : GraphChange;
    /// <param name="Wire">Joined with the first of its sockets that fits.</param>
    /// <param name="Onto">An input that takes what the new one makes of it, where that fits.</param>
    public sealed record Add(GraphOffer Offer, Vector2 At, GraphEnd? Wire = null, GraphEnd? Onto = null) : GraphChange;
    public sealed record Paste(string Copy, Vector2 At, bool KeepsWires = false) : GraphChange;
    public sealed record Bend(GraphWire Wire, Vector2 At) : GraphChange;
    public sealed record Name(string Node, string Title) : GraphChange;
    public sealed record Note(string Node, string? Words) : GraphChange;
    /// <summary>A new group, or another place, size, title or colour for one there is.</summary>
    public sealed record SetGroup(GraphGroup Group) : GraphChange;
}

/// <summary>Whose graph is on a sheet: a material's, a script's. It has the graph, changes it, and says what fits.</summary>
public interface IGraphHost
{
    /// <summary>The graph as it is now: the same object until it changes.</summary>
    GraphModel Graph { get; }

    GraphFit Fits(GraphEnd output, GraphEnd input);

    /// <summary>Does all of it as one step.</summary>
    /// <param name="goesOn">More of the same follows, as while a number is dragged: all of it is one step until <see cref="EndStep"/>.</param>
    void Do(IReadOnlyList<GraphChange> changes, bool goesOn = false);

    void EndStep() { }

    /// <summary>What can be put on the sheet, or of that what fits a wire's end. Those that fit best come first.</summary>
    /// <param name="onto">An input that is to take what the new one gives: only what can stand between the two is offered then.</param>
    IReadOnlyList<GraphOffer> Offers(GraphEnd? wire, GraphEnd? onto = null);

    /// <summary>Another object whenever other nodes may be offered, as once the game's code was read again: a search that is open looks again then.</summary>
    object? OfferedBy => null;

    /// <summary>What words that were typed stand for beside the names of the offers, as a number for one that is just that.</summary>
    IReadOnlyList<GraphOffer> OffersOf(string typed, GraphEnd? wire) => [];

    /// <summary>The ways to join two that do not fit as they are.</summary>
    IReadOnlyList<MenuItem> WaysBetween(GraphEnd output, GraphEnd input) => [];

    /// <summary>Nodes and groups as a text that <see cref="GraphChange.Paste"/> takes; null where that is not possible.</summary>
    string? Copy(IReadOnlyCollection<string> nodes, IReadOnlyCollection<string> groups) => null;

    bool IsCopy(string text) => false;

    /// <summary>The small picture of a node; none while it is not ready.</summary>
    /// <param name="part">The part of the whole that shows it, from 0 to 1.</param>
    PictureId PictureOf(string node, out Box part)
    {
        part = new() { Width = 1, Height = 1 };
        return default;
    }

    /// <summary>Asks for the file or thing of a <see cref="GraphChosen"/>.</summary>
    void Choose(string node, string input) { }

    /// <summary>A node was clicked twice.</summary>
    void Open(string node) { }

    /// <summary>What the graph does while it runs; null while nothing runs it.</summary>
    GraphLive? Live => null;

    /// <summary>On which cards a machine stands while it runs; null while nothing runs it.</summary>
    GraphWalk? Walk => null;

    /// <summary>The values that are looked at now, pointed at or kept in sight: only these need to be told (<see cref="GraphLive.Say"/>). Said each time they are others.</summary>
    void Watch(IReadOnlyCollection<GraphEnd> ends) { }

    /// <summary>The name of a thing was clicked that is a value (<see cref="LiveValue.Thing"/>).</summary>
    void OpenThing(string thing) { }

    /// <summary>Whether a click beside a node's title sets a stop there.</summary>
    bool TakesStops => false;

    /// <summary>It knows groups, which is a comment with what lies in it.</summary>
    bool TakesGroups => true;

    /// <summary>A sign of a node was clicked; or for a stop the place where it would be.</summary>
    void Press(string node, GraphSignKind sign) { }

    /// <summary>What a right click offers beside what the sheet does itself.</summary>
    /// <param name="node">Null for the ground.</param>
    /// <param name="input">Where a row was clicked.</param>
    IReadOnlyList<MenuItem> MenuOf(string? node, string? input) => [];
}

/// <summary>A panel with a graph in it, for the commands that are done to the one in front.</summary>
public interface IShowsGraph
{
    GraphCanvas? Canvas { get; }
}
