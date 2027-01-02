// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

internal enum RowKind : byte { Output, Input, More }

/// <summary>A row of a node: an output, an input, or the one that opens the seldom ones.</summary>
/// <param name="Index">Which of the outputs or inputs it is.</param>
/// <param name="Title">What stands on it, cut to its room.</param>
/// <param name="Words">What its field says; for several numbers there is one of each.</param>
/// <param name="FieldWidth">0 where it has none.</param>
internal readonly record struct NodeRow(RowKind Kind, int Index, string Title, string[] Words, float FieldWidth, bool IsJoined);

/// <summary>A node as it lies on the sheet, measured.</summary>
internal sealed class NodeBox
{
    /// <summary>The node, which is another object once it was moved.</summary>
    public required GraphNode Node { get; set; }
    public required string Title { get; init; }
    /// <summary>What stands small after its title, cut to its room; "" where nothing does.</summary>
    public string SmallTitle { get; init; } = "";
    /// <summary>How wide its title is on the sheet.</summary>
    public float TitleWidth { get; init; }
    public required NodeRow[] Rows { get; init; }
    public required Vector2 Size { get; init; }
    /// <summary>The signs that stand before its title; a stop is on its edge.</summary>
    public GraphSign[] Signs { get; init; } = [];
    /// <summary>It is stopped at, where that is so.</summary>
    public GraphSign? Stop { get; init; }
    /// <summary>It cannot run: its edge says so.</summary>
    public bool IsWrong { get; init; }
    public required float RowsTop { get; init; }
    /// <summary>What it was measured with: it is as it was while this is the same.</summary>
    public required int Seen { get; init; }

    /// <summary>It shows its seldom inputs.</summary>
    public required bool IsOpen { get; init; }

    /// <summary>Where it is now, which is elsewhere than its node says while it is moved.</summary>
    public Vector2 At { get; set; }
    public Vector2 End => At + Size;
    /// <summary>While a wire is in the hand: how it fits each row; none for what it cannot end at.</summary>
    public GraphFit[]? Fits { get; set; }

    public bool Holds(Vector2 place, float beside = 0) => place.X >= At.X - beside && place.Y >= At.Y && place.X <= End.X + beside && place.Y <= End.Y;
    public bool Meets(Vector2 least, Vector2 most) => At.X <= most.X && At.Y <= most.Y && End.X >= least.X && End.Y >= least.Y;

    public float MiddleOf(int row) => At.Y + RowsTop + (row + 0.5f) * GraphLook.Row;

    /// <summary>Where the wire of a row ends.</summary>
    public Vector2 SocketOf(int row) => Node.IsBend ? At + Size / 2 : new(Rows[row].Kind == RowKind.Output ? End.X : At.X, MiddleOf(row));

    public int RowAt(float height)
    {
        var row = (int)MathF.Floor((height - At.Y - RowsTop) / GraphLook.Row);
        return row >= 0 && row < Rows.Length ? row : -1;
    }

    public bool IsCard => Node.Card is not null;

    public int RowOf(string socket, bool isOutput)
    {
        for (var row = 0; row < Rows.Length; row++)
            if (Rows[row] is { Kind: not RowKind.More } each && each.Kind == RowKind.Output == isOutput && SocketAt(row)!.Name == socket) return row;
        return -1;
    }

    public GraphSocket? SocketAt(int row) => Rows[row] switch
    {
        { Kind: RowKind.Output, Index: var index } => Node.Outputs[index],
        { Kind: RowKind.Input, Index: var index } => Node.Inputs[index],
        _ => null,
    };

    /// <summary>Whether a wire can end at a row.</summary>
    public bool HasSocket(int row) => SocketAt(row) is { HasNoSocket: false };

    public GraphEnd EndOf(int row) => new(Node.Key, SocketAt(row)!.Name, Rows[row].Kind == RowKind.Output);
}

/// <summary>A wire between two rows of nodes, or an arrow between two cards.</summary>
internal readonly record struct WireBox(GraphWire Wire, NodeBox From, int FromRow, NodeBox To, int ToRow)
{
    public bool IsArrow => From.IsCard;
    public ArrowLane Lane { get; init; } = ArrowLane.Alone;
    /// <summary>What stands beside an arrow, cut to its room, and how wide that is.</summary>
    public string Words { get; init; } = "";
    public float WordsWidth { get; init; }

    public GraphCurve Curve => IsArrow ? Lane.Between(From, To) : new(From.SocketOf(FromRow), To.SocketOf(ToRow));

    public const float WordsHeight = 16, WordsInset = 4;
    public Vector2 WordsSize => new(WordsWidth * GraphLook.CardWordsSize / GraphLook.TextSize + 2 * WordsInset, WordsHeight);
    public Vector2 WordsMiddle => Lane.WordsAt(Curve, WordsSize);
}

/// <summary>A graph laid out: where each node, row and wire is. Only what changed is measured again.</summary>
internal sealed class GraphSheet
{
    private const int MostFieldParts = 4;
    private readonly Dictionary<string, NodeBox> _byKey = [];
    private readonly HashSet<GraphEnd> _joined = [];
    private GraphModel? _laid;
    private int _openedSeen;
    private Dictionary<string, Vector2>? _arranged;

    public List<NodeBox> Nodes { get; } = [];
    public List<WireBox> Wires { get; } = [];
    public GraphModel Model => _laid ?? GraphModel.Empty;
    /// <summary>How often it was laid out: who has something of it keeps the number.</summary>
    public int Version { get; private set; }

    public NodeBox? Find(string key) => _byKey.GetValueOrDefault(key);

    /// <summary>Which wire goes from one end to another, and which one comes to an input.</summary>
    private readonly Dictionary<(GraphEnd From, GraphEnd To), int> _wireAt = [];
    private readonly Dictionary<GraphEnd, int> _wireInto = [];
    private int _wiresKnown = -1;

    /// <summary>A wire of the graph as it is laid; null where there is none any more. For what is asked often.</summary>
    public WireBox? Find(GraphWire wire)
    {
        KnowWires();
        return _wireAt.TryGetValue((wire.From, wire.To), out var index) ? Wires[index] : null;
    }

    /// <summary>The wire that comes to an input; the last of several.</summary>
    public WireBox? WireInto(GraphEnd input)
    {
        KnowWires();
        return _wireInto.TryGetValue(input, out var index) ? Wires[index] : null;
    }

    private void KnowWires()
    {
        if (_wiresKnown == Version) return;
        _wiresKnown = Version;
        _wireAt.Clear();
        _wireInto.Clear();
        for (var index = 0; index < Wires.Count; index++)
        {
            var wire = Wires[index].Wire;
            (_wireAt[(wire.From, wire.To)], _wireInto[wire.To]) = (index, index);
        }
    }

    /// <summary>Where the nodes were put that nobody had placed; null where the graph says it itself.</summary>
    public IReadOnlyDictionary<string, Vector2>? Arranged => _arranged;

    /// <summary>Follows the graph.</summary>
    /// <returns>Whether anything is another than before.</returns>
    public bool Follow(GraphModel model, HashSet<string> opened, PanelUi ui)
    {
        if (ReferenceEquals(model, _laid) && _openedSeen == opened.Count) return false;
        var before = _laid;
        (_laid, _openedSeen) = (model, opened.Count);
        Version++;
        if (before is null || !FollowNodes(before, model, opened, ui)) LayAll(model, opened, ui);
        Place(model);
        ClearWords();
        return true;
    }

    /// <summary>The places of arrows' words by the squares of the sheet they are in, and those squares' side.</summary>
    private readonly Dictionary<(int, int), List<(Vector2 From, Vector2 To)>> _said = [];
    private const float SaidSide = 160;

    /// <summary>Words that would stand on those of another arrow, or on a card, go along their own arrow to where nothing is, and where it is too short for that, past the card.</summary>
    private void ClearWords()
    {
        if (!Nodes.Exists(static box => box.IsCard)) return;
        foreach (var said in _said.Values) said.Clear();
        foreach (var box in Nodes) Takes(box.At, box.End);
        ReadOnlySpan<float> spots = [0, -0.14f, 0.14f, -0.26f, 0.26f, -0.36f, 0.36f];
        ReadOnlySpan<float> pasts = [0, 13, 26, 39];
        const float Least = 0.1f, Most = 0.9f;
        for (var index = 0; index < Wires.Count; index++)
        {
            var wire = Wires[index];
            if (!wire.IsArrow || wire.Words.Length == 0) continue;
            var (curve, half, settled) = (wire.Curve, wire.WordsSize / 2, wire.Lane with { Spot = wire.Lane.Home, Past = 0 });
            settled = Clear(settled, pasts, spots) ?? settled;
            Wires[index] = wire with { Lane = settled };
            var at = settled.WordsAt(curve, wire.WordsSize);
            Takes(at - half, at + half);

            ArrowLane? Clear(ArrowLane usual, ReadOnlySpan<float> pasts, ReadOnlySpan<float> spots)
            {
                foreach (var past in pasts)
                    foreach (var spot in spots)
                    {
                        var lane = usual with { Spot = usual.Home + spot, Past = past };
                        var middle = lane.WordsAt(curve, wire.WordsSize);
                        if (lane.Spot is >= Least and <= Most && !IsTaken(middle - half, middle + half)) return lane;
                    }
                return null;
            }
        }
    }

    private static (int X, int Y) SquareOf(Vector2 place) => ((int)MathF.Floor(place.X / SaidSide), (int)MathF.Floor(place.Y / SaidSide));

    private void Takes(Vector2 from, Vector2 to)
    {
        var (first, last) = (SquareOf(from), SquareOf(to));
        for (var x = first.X; x <= last.X; x++)
            for (var y = first.Y; y <= last.Y; y++)
            {
                if (!_said.TryGetValue((x, y), out var said)) _said[(x, y)] = said = [];
                said.Add((from, to));
            }
    }

    private bool IsTaken(Vector2 from, Vector2 to)
    {
        var (first, last) = (SquareOf(from), SquareOf(to));
        for (var x = first.X; x <= last.X; x++)
            for (var y = first.Y; y <= last.Y; y++)
                if (_said.TryGetValue((x, y), out var said))
                    foreach (var other in said)
                        if (from.X < other.To.X && from.Y < other.To.Y && to.X > other.From.X && to.Y > other.From.Y) return true;
        return false;
    }

    /// <summary>Follows a graph with the same wires, where only nodes are others, as while a number is dragged: they alone are looked at.</summary>
    private bool FollowNodes(GraphModel before, GraphModel model, HashSet<string> opened, PanelUi ui)
    {
        if (model.Nodes.Count != before.Nodes.Count || !ReferenceEquals(model.Wires, before.Wires) && !model.Wires.SequenceEqual(before.Wires)) return false;
        for (var index = 0; index < Nodes.Count; index++)
            if (Nodes[index].Node.Key != model.Nodes[index].Key) return false;
        for (var index = 0; index < Nodes.Count; index++)
        {
            var (node, box) = (model.Nodes[index], Nodes[index]);
            var isOpen = opened.Contains(node.Key);
            var seen = ReferenceEquals(node, box.Node) && box.IsOpen == isOpen ? box.Seen : SeenOf(node, isOpen);
            if (ReferenceEquals(node, box.Node) && box.Seen == seen) continue;
            // Only moved: all else of it is what it was.
            if (box.Seen == seen && node with { At = box.Node.At } == box.Node) box.Node = node;
            else Nodes[index] = _byKey[node.Key] = Measured(node, isOpen, seen, ui);
        }
        foreach (var box in Nodes) box.At = box.Node.At;
        for (var index = 0; index < Wires.Count; index++)
        {
            var wire = Wires[index];
            var (from, to) = (Find(wire.From.Node.Key)!, Find(wire.To.Node.Key)!);
            if (ReferenceEquals(from, wire.From) && ReferenceEquals(to, wire.To)) continue;
            if (Laid(wire.Wire) is not { } laid) return false;
            Wires[index] = laid with { Lane = wire.Lane, Words = wire.Words, WordsWidth = wire.WordsWidth };
        }
        return true;
    }

    private WireBox? Laid(GraphWire wire)
    {
        if (Find(wire.From.Node) is not { } from || Find(wire.To.Node) is not { } to || from.IsCard != to.IsCard) return null;
        if (from.IsCard) return new(wire, from, -1, to, -1);
        return from.RowOf(wire.From.Socket, true) is >= 0 and var fromRow && to.RowOf(wire.To.Socket, false) is >= 0 and var toRow ? new(wire, from, fromRow, to, toRow) : null;
    }

    /// <summary>Puts the arrows between the same two cards beside each other, and measures what is said of each.</summary>
    private void LayArrows(PanelUi ui)
    {
        const float MostWords = 190;
        var between = new Dictionary<(NodeBox, NodeBox), (List<int> Forth, List<int> Back)>();
        for (var index = 0; index < Wires.Count; index++)
        {
            var wire = Wires[index];
            if (!wire.IsArrow) continue;
            var said = wire.Wire.Words is { Length: > 0 } words ? Cut(words, MostWords, ui) : "";
            wire = Wires[index] = wire with { Words = said, WordsWidth = said.Length > 0 ? ui.WidthOf(said) : 0 };
            if (between.TryGetValue((wire.To, wire.From), out var other) && wire.From != wire.To)
            {
                other.Back.Add(index);
                continue;
            }
            if (!between.TryGetValue((wire.From, wire.To), out var own)) between[(wire.From, wire.To)] = own = ([], []);
            own.Forth.Add(index);
        }
        foreach (var ((first, second), (forth, back)) in between)
            if (first != second) ArrowLane.Share(Wires, forth, back, MathF.Min(first.Size.Y, second.Size.Y));
            else
                for (var nth = 0; nth < forth.Count; nth++) Wires[forth[nth]] = Wires[forth[nth]] with { Lane = ArrowLane.Alone with { Nth = nth } };
    }

    private void LayAll(GraphModel model, HashSet<string> opened, PanelUi ui)
    {
        _joined.Clear();
        foreach (var wire in model.Wires)
        {
            _joined.Add(wire.From);
            _joined.Add(wire.To);
        }
        var before = new Dictionary<string, NodeBox>(_byKey);
        Nodes.Clear();
        _byKey.Clear();
        foreach (var node in model.Nodes)
        {
            var isOpen = opened.Contains(node.Key);
            var seen = SeenOf(node, isOpen);
            if (!before.TryGetValue(node.Key, out var box) || !ReferenceEquals(box.Node, node) || box.Seen != seen) box = Measured(node, isOpen, seen, ui);
            box.At = node.At;
            Nodes.Add(box);
            _byKey[node.Key] = box;
        }
        Wires.Clear();
        foreach (var wire in model.Wires)
            if (Laid(wire) is { } laid) Wires.Add(laid);
        if (Nodes.Exists(static box => box.IsCard)) LayArrows(ui);
    }

    private void Place(GraphModel model)
    {
        if (!model.IsUnplaced)
        {
            _arranged = null;
            return;
        }
        // Those that are there already stay where they were put.
        if (_arranged is null || Nodes.Exists(box => !_arranged.ContainsKey(box.Node.Key))) _arranged = GraphArrange.Of(Nodes, Wires, Vector2.Zero);
        foreach (var box in Nodes) box.At = _arranged[box.Node.Key];
    }

    private int SeenOf(GraphNode node, bool isOpen)
    {
        var seen = new HashCode();
        seen.Add(isOpen);
        foreach (var input in node.Inputs) seen.Add(_joined.Contains(new(node.Key, input.Name, false)));
        foreach (var output in node.Outputs) seen.Add(_joined.Contains(new(node.Key, output.Name, true)));
        return seen.ToHashCode();
    }

    private NodeBox Measured(GraphNode node, bool isOpen, int seen, PanelUi ui)
    {
        const float BesideTitle = 34, MarkRoom = 20, BesideField = 8, BeforeSmall = GraphLook.BeforeSmall, LeastSmall = 24;
        if (node.IsBend)
        {
            NodeRow[] ends = [new(RowKind.Output, 0, "", [], 0, true), new(RowKind.Input, 0, "", [], 0, true)];
            return new() { Node = node, Title = "", Rows = ends, Size = new(GraphLook.Bend), RowsTop = 0, Seen = seen, IsOpen = isOpen };
        }
        if (node.Card is { } card) return MeasuredCard(node, card, isOpen, seen, ui);
        var (rows, hidden) = (new List<NodeRow>(node.Inputs.Count + node.Outputs.Count + 1), 0);
        var marks = (node.IsWatched ? 1 : 0) + (node.Note is null ? 0 : 1) + (node.Fault is null ? 0 : 1);
        GraphSign[] signs = [.. node.Signs.Where(static sign => sign.Kind != GraphSignKind.Stop)];
        var beside = BesideTitle + (marks + signs.Length) * MarkRoom;
        var small = node.SmallTitle is { Length: > 0 } words ? BeforeSmall + ui.WidthOf(words) * GraphLook.SmallTextSize / GraphLook.TextSize : 0;
        var width = ui.WidthOf(node.Title, strong: true) + small + beside;
        for (var index = 0; index < node.Inputs.Count; index++)
            if (node.Inputs[index].IsFlow) AddInput(index);
        for (var index = 0; index < node.Outputs.Count; index++)
        {
            var output = node.Outputs[index];
            rows.Add(new(RowKind.Output, index, output.Title, [], 0, _joined.Contains(new(node.Key, output.Name, true))));
            width = MathF.Max(width, ui.WidthOf(output.Title) + 2 * GraphLook.WordsInset);
        }
        for (var index = 0; index < node.Inputs.Count; index++)
            if (!node.Inputs[index].IsFlow) AddInput(index);
        if (hidden > 0 || isOpen && node.Inputs.Any(static input => input.IsSeldom)) rows.Add(new(RowKind.More, hidden, "", [], 0, false));
        // As wide as whole squares of the sheet are, so that nodes below each other often are alike.
        width = Math.Clamp(MathF.Ceiling(width / GraphLook.Cell) * GraphLook.Cell, GraphLook.LeastWidth, GraphLook.MostWidth);
        for (var row = 0; row < rows.Count; row++)
        {
            var room = width - GraphLook.WordsInset * 2 - (rows[row].FieldWidth > 0 ? rows[row].FieldWidth + BesideField - GraphLook.WordsInset + GraphLook.FieldInset : 0);
            rows[row] = rows[row] with { Title = Cut(rows[row].Title, room, ui) };
        }
        var top = GraphLook.Header + (node.HasPicture ? GraphLook.PictureInset * 2 + GraphLook.PictureHeight : GraphLook.Foot / 2);
        var title = Cut(node.Title, width - beside, ui, strong: true);
        var titleWidth = ui.WidthOf(title, strong: true);
        // The title itself goes first: what is small has the room that is left.
        var left = (width - beside - titleWidth - BeforeSmall) * GraphLook.TextSize / GraphLook.SmallTextSize;
        return new()
        {
            Node = node, Title = title, TitleWidth = titleWidth, SmallTitle = small > 0 && left >= LeastSmall ? Cut(node.SmallTitle!, left, ui) : "", Rows = [.. rows],
            Size = new(width, top + rows.Count * GraphLook.Row + GraphLook.Foot), RowsTop = top, Seen = seen, IsOpen = isOpen,
            Signs = signs, Stop = node.Signs.FirstOrDefault(static sign => sign.Kind == GraphSignKind.Stop), IsWrong = node.Fault is not null || Array.Exists(signs, static sign => sign.Kind == GraphSignKind.Fault),
        };

        void AddInput(int index)
        {
            var input = node.Inputs[index];
            var isJoined = _joined.Contains(new(node.Key, input.Name, false));
            if (input.IsSeldom && !isJoined && !isOpen)
            {
                hidden++;
                return;
            }
            var (words, field) = isJoined ? ([], 0) : FieldOf(input, ui);
            rows.Add(new(RowKind.Input, index, input.Title, words, field, isJoined));
            width = MathF.Max(width, ui.WidthOf(input.Title) + GraphLook.WordsInset + (field > 0 ? BesideField + field + GraphLook.FieldInset : GraphLook.WordsInset));
        }
    }

    private static NodeBox MeasuredCard(GraphNode node, GraphCard card, bool isOpen, int seen, PanelUi ui)
    {
        float Small(string? words) => words is { Length: > 0 } ? ui.WidthOf(words) * GraphLook.CardWordsSize / GraphLook.TextSize : 0;
        var title = ui.WidthOf(node.Title, strong: true);
        if (card.IsPill)
        {
            var wide = MathF.Ceiling((title + 2 * GraphLook.CardTitle) / GraphLook.Cell) * GraphLook.Cell;
            return new() { Node = node, Title = node.Title, TitleWidth = title, Rows = [], Size = new(MathF.Max(GraphLook.PillWidth, wide), GraphLook.PillHeight), RowsTop = 0, Seen = seen, IsOpen = isOpen };
        }
        var beside = GraphLook.CardTitle + GraphLook.CardInset + (card.Mark is null ? 0 : Small(card.Mark) + GraphLook.CardInset) + (node.Fault is null ? 0 : GraphLook.CardTitle - GraphLook.CardInset);
        var width = MathF.Ceiling(MathF.Max(title + beside, Small(card.Words) + 2 * GraphLook.CardInset) / GraphLook.Cell) * GraphLook.Cell;
        width = Math.Clamp(width, GraphLook.CardWidth, GraphLook.MostWidth);
        var cut = Cut(node.Title, width - beside, ui, strong: true);
        return new()
        {
            Node = node, Title = cut, TitleWidth = ui.WidthOf(cut, strong: true), SmallTitle = Cut(card.Words ?? "", (width - 2 * GraphLook.CardInset) * GraphLook.TextSize / GraphLook.CardWordsSize, ui),
            Rows = [], Size = new(width, GraphLook.CardHeight), RowsTop = 0, Seen = seen, IsOpen = isOpen, IsWrong = node.Fault is not null,
        };
    }

    /// <summary>What a field says and how wide it is.</summary>
    private static (string[] Words, float Width) FieldOf(GraphSocket input, PanelUi ui)
    {
        const float LeastNumber = 56, LeastPart = 40, BetweenParts = 2, BesideWords = 14, IconRoom = 18, MostWords = 124, Tick = 16;
        if (input.From is { } from) return ([Cut(from, MostWords - BesideWords - IconRoom, ui)], MathF.Min(MostWords, ui.WidthOf(from) + BesideWords + IconRoom));
        (string[], float) Said(string words, float beside = 0) => ([Cut(words, MostWords - BesideWords - beside, ui)], Math.Clamp(ui.WidthOf(words) + BesideWords + beside, LeastNumber, MostWords));
        switch (input.Field)
        {
            case GraphNumber number:
                var said = SaidOf(number.Value, number.Look, MostWords - BesideWords, ui);
                return ([said], MathF.Max(LeastNumber, ui.WidthOf(said) + BesideWords));
            case GraphNumbers numbers:
                // Only a unit that is a mere sign has room in fields so narrow.
                var look = numbers.Look.Unit is "°" or "%" ? numbers.Look : numbers.Look with { Unit = null };
                string[] parts = [.. numbers.Values.Take(MostFieldParts).Select(value => SaidOf(value, look, LeastPart - 6, ui))];
                return (parts, parts.Length * LeastPart + (parts.Length - 1) * BetweenParts);
            case GraphColor: return ([""], LeastNumber);
            case GraphTick: return ([""], Tick);
            case GraphChoice choice: return Said(choice.Choices.FirstOrDefault(each => each.Value == choice.Value).Title ?? choice.Value, IconRoom);
            case GraphText text: return Said(text.IsLong ? FirstLineOf(text.Value) : text.Value);
            case GraphChosen chosen: return Said(chosen.Title ?? "", chosen.Icon is null ? 0 : IconRoom);
            case GraphWords words: return Said(words.Words);
            default: return ([], 0);
        }
    }

    private static string FirstLineOf(string words) => words.AsSpan().IndexOfAny("\r\n") is >= 0 and var end ? words[..end] + "…" : words;

    /// <summary>A number with as many places as it has room for.</summary>
    private static string SaidOf(double value, NumberLook look, float room, PanelUi ui)
    {
        string Of(double number) => ui.Written(number, look.Places) + (look.Unit is null or "" ? "" : look.Unit is "°" or "%" ? look.Unit : "\u2009" + look.Unit);
        return PanelUi.Rounded(Of(value), value, Of, words => ui.WidthOf(words) <= room);
    }

    private static string Cut(string words, float room, PanelUi ui, bool strong = false)
    {
        const string Dots = "…";
        if (ui.WidthOf(words, strong) <= room) return words;
        var (fits, fails) = (0, words.Length);
        while (fails - fits > 1)
        {
            var tried = (fits + fails) / 2;
            if (ui.WidthOf(words[..tried] + Dots, strong) <= room) fits = tried;
            else fails = tried;
        }
        return fits == 0 ? "" : words[..fits].TrimEnd() + Dots;
    }

    /// <summary>The part of the sheet that the nodes and groups are in.</summary>
    public (Vector2 Least, Vector2 Most) Bounds(Func<NodeBox, bool>? which = null)
    {
        var (least, most) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var box in Nodes)
            if (which?.Invoke(box) ?? true) (least, most) = (Vector2.Min(least, box.At), Vector2.Max(most, box.End));
        if (which is null)
            foreach (var group in Model.Groups) (least, most) = (Vector2.Min(least, group.At), Vector2.Max(most, group.At + group.Size));
        return least.X > most.X ? default : (least, most);
    }
}
