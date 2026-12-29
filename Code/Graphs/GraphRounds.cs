// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Graphs;

/// <summary>Tells whether another wire would lead round in a circle, for a kind of graph in which nothing may be made of itself. A wire in the hand asks it of every node there
/// is, and one end is always the same: what is reached from that one is looked up once.</summary>
/// <param name="wires">Of the graph as it is: it is made anew for another.</param>
public sealed class GraphRounds<TNode>(IEnumerable<(TNode From, TNode To)> wires) where TNode : notnull
{
    private sealed record Reached(TNode Node, bool IsUp, HashSet<TNode> Nodes);

    private readonly (TNode From, TNode To)[] _wires = [.. wires];
    private Reached? _reached;
    private TNode? _lastTo;

    /// <summary>Whether one node is already made of the other that it is to go into.</summary>
    public bool LeadsRound(TNode from, TNode to)
    {
        var alike = EqualityComparer<TNode>.Default;
        var isSameTo = alike.Equals(_lastTo, to);
        _lastTo = to;
        if (_reached is not { } known || !alike.Equals(known.Node, known.IsUp ? from : to))
            _reached = known = isSameTo ? new(to, false, From(to, _wires.ToLookup(static wire => wire.From, static wire => wire.To))) : new(from, true, From(from, _wires.ToLookup(static wire => wire.To, static wire => wire.From)));
        return known.Nodes.Contains(known.IsUp ? to : from);
    }

    /// <summary>A node and all that is reached from it.</summary>
    private static HashSet<TNode> From(TNode node, ILookup<TNode, TNode> next)
    {
        var reached = new HashSet<TNode> { node };
        var open = new Stack<TNode>([node]);
        while (open.TryPop(out var at))
            foreach (var other in next[at])
                if (reached.Add(other)) open.Push(other);
        return reached;
    }
}
