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

public sealed record GraphChoice(string Value, IReadOnlyList<(string Value, string Title)> Choices) : GraphField;

public sealed record GraphTick(bool Value) : GraphField;

public sealed record GraphText(string Value) : GraphField;

/// <summary>A file or another thing that is chosen elsewhere: a click asks <see cref="IGraphHost.Choose"/>.</summary>
/// <param name="Title">Its name; null while there is none.</param>
public sealed record GraphAsset(string? Title) : GraphField
{
    public string? Icon { get; init; }
    public bool IsMissing { get; init; }
}

/// <summary>Words that cannot be changed here.</summary>
public sealed record GraphWords(string Words) : GraphField;

/// <summary>One end of a wire.</summary>
public readonly record struct GraphEnd(string Node, string Socket, bool IsOutput);

/// <param name="From">An output.</param>
/// <param name="To">An input.</param>
public readonly record struct GraphWire(GraphEnd From, GraphEnd To)
{
    /// <summary>What comes through it does not fit: it is drawn broken.</summary>
    public bool IsWrong { get; init; }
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
    public string? Group { get; init; }
    public string? Icon { get; init; }
    public string Family { get; init; } = GraphLook.OtherFamily;
    public string? Help { get; init; }
    /// <summary>What else people call it, as "lerp".</summary>
    public IReadOnlyList<string> OtherNames { get; init; } = [];
    /// <summary>It is shown before anything is typed.</summary>
    public bool IsEveryday { get; init; }
    /// <summary>What whoever made the offer knows it by.</summary>
    public object? Of { get; init; }
}

/// <summary>Something done to a graph. Several that are done at once are one step.</summary>
public abstract record GraphChange
{
    private GraphChange() { }

    public sealed record Move(string Node, Vector2 At) : GraphChange;
    /// <summary>A wire; one that came to the input before is gone.</summary>
    public sealed record Join(GraphEnd From, GraphEnd To) : GraphChange;
    public sealed record Cut(GraphWire Wire) : GraphChange;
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

    /// <summary>Asks for the file or thing of a <see cref="GraphAsset"/>.</summary>
    void Choose(string node, string input) { }

    /// <summary>A node was clicked twice.</summary>
    void Open(string node) { }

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
