// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Graphs;

/// <summary>A theme's colours and shapes for graphs. Families of nodes and types of sockets are rows of the theme's file, so another kind of graph
/// brings its own.</summary>
internal sealed class GraphLook(Theme theme)
{
    public const string OtherFamily = "other";
    internal const string Families = "graph.family.";
    private const string Types = "graph.type.", Shapes = "graph.shape.";

    // The sizes of a node, in units of the sheet.
    public const float Cell = 12, GridStep = 24, StrongStep = 5, Header = 26, Row = 23, Round = 6, LeastWidth = 180, MostWidth = 264;
    public const float PictureHeight = 92, PictureInset = 6, Foot = 4, WordsInset = 11, FieldInset = 7, FieldHeight = 18, FieldRound = 4, TextSize = 12, SmallTextSize = 10, BeforeSmall = 7, IconSize = 16;
    public const float Socket = 12, SocketReach = 11, Bend = 12;
    /// <summary>A stop on the left end of a title, how far from its middle it is taken, and how wide each sign before the title is.</summary>
    public const float StopSize = 14, StopReach = 9, SignStep = 20, SignInset = 3;

    /// <summary>The sizes of a card, whose title is in its upper half and what it says in the lower.</summary>
    public const float CardWidth = 192, CardHeight = 60, CardInset = 13, CardTitle = 37, CardTitleAt = 19, CardWordsAt = 39, CardWordsSize = 11, CardRound = 7;
    public const float PillWidth = 120, PillHeight = 36;

    private readonly Dictionary<string, Color> _colors = [];
    private readonly Dictionary<string, Corners> _shapes = [];

    public Theme Theme { get; } = theme;
    public Color Ground { get; } = theme["graph.ground"];
    public Color Line { get; } = theme["graph.line"];
    public Color StrongLine { get; } = theme["graph.line.strong"];
    public Color Node { get; } = theme["graph.node"];
    public Color NodeEdge { get; } = theme["graph.node.edge"];
    public Color OnHeader { get; } = theme["graph.header.text"];
    public Color Pill { get; } = theme["graph.pill"];
    public Color Group { get; } = theme["graph.group"];
    public Color Stop { get; } = theme["graph.stop"];
    public Color Arrow { get; } = theme["graph.arrow"];
    public Color OnPill { get; } = theme["graph.card.text"];

    public Color OfFamily(string family) => Named(Families, family);
    public Color OfType(string type) => Named(Types, type);

    private Color Named(string kind, string name)
    {
        var whole = kind + name;
        if (!_colors.TryGetValue(whole, out var color)) _colors[whole] = color = Theme.Of(whole, Theme[Families + OtherFamily]);
        return color;
    }

    /// <summary>How the corners of a type's socket are rounded: all alike, or by the theme, where colours alone are not to tell types apart.</summary>
    public Corners ShapeOf(string type)
    {
        const float Whole = Socket / 2, Sharp = 1;
        if (_shapes.TryGetValue(type, out var known)) return known;
        return _shapes[type] = (int)Theme.SizeOf(Shapes + type) switch
        {
            1 => Corners.All(Sharp),
            2 => new Corners { TopLeft = Whole, TopRight = Sharp, BottomRight = Whole, BottomLeft = Sharp },
            3 => new Corners { TopLeft = Whole, TopRight = Whole, BottomRight = Sharp, BottomLeft = Whole },
            4 => new Corners { TopLeft = Sharp, TopRight = Whole, BottomRight = Whole, BottomLeft = Sharp },
            _ => Corners.All(Whole),
        };
    }
}
