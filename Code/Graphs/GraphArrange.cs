// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Workbench.Graphs;

/// <summary>Puts nodes in columns, so that all wires go to the right and few cross. The same graph is always arranged alike.</summary>
internal static class GraphArrange
{
    /// <summary>Where a group begins or ends there is room for its edge and its title.</summary>
    private const float BetweenColumns = 72, BetweenNodes = 24, BesideGroup = 60;
    /// <summary>Between cards there is room for the arrows and what stands beside them.</summary>
    private const float BetweenCards = 156, CardsApart = 108;
    /// <summary>How often the order in the columns is gone over, back and forth.</summary>
    private const int Passes = 4;

    /// <param name="corner">Where the upper left of all of them is to be.</param>
    /// <param name="groupOf">Nodes of one group stay together in their columns.</param>
    /// <returns>A place for each node, by its key.</returns>
    public static Dictionary<string, Vector2> Of(IReadOnlyList<NodeBox> nodes, IReadOnlyList<WireBox> wires, Vector2 corner, Func<NodeBox, string?>? groupOf = null)
    {
        // The number of the group each is in; -1 for none.
        var groups = new int[nodes.Count];
        var groupNumber = new Dictionary<string, int>();
        for (var index = 0; index < nodes.Count; index++)
            groups[index] = groupOf?.Invoke(nodes[index]) is not { } group ? -1 : groupNumber.TryGetValue(group, out var known) ? known : groupNumber[group] = groupNumber.Count;
        var number = new Dictionary<NodeBox, int>(nodes.Count);
        for (var index = 0; index < nodes.Count; index++) number[nodes[index]] = index;
        // The neighbours of each, with how far down their socket is.
        var (before, after) = (Lists(nodes.Count), Lists(nodes.Count));
        foreach (var wire in wires)
        {
            if (!number.TryGetValue(wire.From, out var from) || !number.TryGetValue(wire.To, out var to) || from == to) continue;
            before[to].Add(from);
            after[from].Add(to);
        }
        var isOfCards = nodes.Count > 0 && nodes.All(static box => box.IsCard);
        var apart = isOfCards ? CardsApart : BetweenNodes;
        var columns = isOfCards ? StepsFromStart(nodes, before, after) : Columns(before, after);
        var order = Lists(columns.Length == 0 ? 0 : columns.Max() + 1);
        for (var index = 0; index < nodes.Count; index++) order[columns[index]].Add(index);

        var (middle, wanted, place) = (new float[nodes.Count], new float[nodes.Count], new float[nodes.Count]);
        foreach (var column in order) Stack(column, nodes, groups, middle, null, apart);
        // Those of a group stand together, where they want to be on the whole.
        Comparison<int> byPlace = (first, second) => place[first] != place[second] ? place[first].CompareTo(place[second])
            : groups[first] != groups[second] ? groups[first].CompareTo(groups[second])
            : wanted[first] != wanted[second] ? wanted[first].CompareTo(wanted[second]) : first.CompareTo(second);
        var (sums, counts) = (new float[groupNumber.Count], new int[groupNumber.Count]);
        for (var pass = 0; pass < Passes; pass++)
        {
            // Rightwards each column goes by what comes to it, and leftwards by what it goes to.
            var isForth = pass % 2 == 1;
            var beside = isForth ? before : after;
            for (var step = 0; step < order.Length; step++)
            {
                var column = order[isForth ? step : order.Length - 1 - step];
                Array.Clear(sums);
                Array.Clear(counts);
                foreach (var index in column)
                {
                    wanted[index] = place[index] = MiddleOf(beside[index], middle, middle[index]);
                    if (groups[index] < 0) continue;
                    sums[groups[index]] += wanted[index];
                    counts[groups[index]]++;
                }
                foreach (var index in column)
                    if (groups[index] is >= 0 and var group) place[index] = sums[group] / counts[group];
                column.Sort(byPlace);
                Stack(column, nodes, groups, middle, wanted, apart);
            }
        }

        var places = new Dictionary<string, Vector2>(nodes.Count);
        var top = nodes.Count == 0 ? 0 : Enumerable.Range(0, nodes.Count).Min(index => middle[index] - nodes[index].Size.Y / 2);
        var left = 0f;
        // The first column is that of the ends, which stand at the right.
        for (var column = order.Length - 1; column >= 0; column--)
        {
            foreach (var index in order[column]) places[nodes[index].Node.Key] = OnGrid(corner + new Vector2(left, middle[index] - nodes[index].Size.Y / 2 - top));
            if (order[column].Count > 0) left += order[column].Max(index => nodes[index].Size.X) + (isOfCards ? BetweenCards : BetweenColumns);
        }
        return places;
    }

    public static Vector2 OnGrid(Vector2 place) => new(MathF.Round(place.X / GraphLook.Cell) * GraphLook.Cell, MathF.Round(place.Y / GraphLook.Cell) * GraphLook.Cell);

    private static float MiddleOf(List<int> neighbours, float[] middle, float otherwise)
    {
        var sum = 0f;
        foreach (var index in neighbours) sum += middle[index];
        return neighbours.Count > 0 ? sum / neighbours.Count : otherwise;
    }

    private static List<int>[] Lists(int count)
    {
        var lists = new List<int>[count];
        for (var index = 0; index < count; index++) lists[index] = [];
        return lists;
    }

    /// <summary>The columns of the cards of a machine, that of its last ones first: each card is as far along as the shortest way to it is long, from where the machine is come into.</summary>
    private static int[] StepsFromStart(IReadOnlyList<NodeBox> nodes, List<int>[] before, List<int>[] after)
    {
        var steps = new int[nodes.Count];
        Array.Fill(steps, -1);
        var next = new Queue<int>();
        // All that nothing leads to is begun with at once, and what can still not be come to follows the first of it.
        foreach (var sign in Enumerable.Range(0, nodes.Count).Where(index => before[index].Count == 0 && IsSign(index))) Begin(sign);
        Follow();
        foreach (var begin in Enumerable.Range(0, nodes.Count).Where(index => before[index].Count == 0).Concat(Enumerable.Range(0, nodes.Count)))
        {
            if (steps[begin] >= 0) continue;
            Begin(begin);
            Follow();
        }
        var last = steps.Max();
        for (var index = 0; index < nodes.Count; index++)
            // Where a machine is left stands behind all others.
            steps[index] = IsSign(index) && after[index].Count == 0 && before[index].Count > 0 ? 0 : last - steps[index];
        return steps;

        bool IsSign(int index) => nodes[index].Node.Card!.IsPill;

        void Begin(int index)
        {
            steps[index] = IsSign(index) ? 0 : 1;
            next.Enqueue(index);
        }

        void Follow()
        {
            while (next.TryDequeue(out var index))
                foreach (var to in after[index])
                {
                    if (steps[to] >= 0) continue;
                    steps[to] = steps[index] + 1;
                    next.Enqueue(to);
                }
        }
    }

    /// <summary>For each node the longest way from it to an end. A wire that leads back in a circle counts for nothing.</summary>
    private static int[] Columns(List<int>[] before, List<int>[] after)
    {
        var columns = new int[before.Length];
        var left = after.Select(static each => each.Count).ToArray();
        var ready = new Queue<int>(Enumerable.Range(0, before.Length).Where(index => left[index] == 0));
        var done = new bool[before.Length];
        for (var count = 0; count < before.Length; count++)
        {
            // In a circle none is ready: the first that is left begins it.
            if (!ready.TryDequeue(out var index)) index = Array.IndexOf(done, false);
            if (done[index])
            {
                count--;
                continue;
            }
            done[index] = true;
            foreach (var source in before[index])
            {
                if (done[source]) continue;
                columns[source] = Math.Max(columns[source], columns[index] + 1);
                if (--left[source] == 0) ready.Enqueue(source);
            }
        }
        return columns;
    }

    /// <summary>Puts a column's nodes below each other in their order, each as near as there is room to where it wants to be.</summary>
    private static void Stack(List<int> column, IReadOnlyList<NodeBox> nodes, int[] groups, float[] middle, float[]? wanted, float apart)
    {
        var (foot, above) = (float.MinValue, -1);
        foreach (var index in column)
        {
            var half = nodes[index].Size.Y / 2;
            var own = wanted?[index] ?? 0;
            middle[index] = foot == float.MinValue ? own : MathF.Max(own, foot + (groups[above] == groups[index] ? apart : MathF.Max(apart, BesideGroup)) + half);
            (foot, above) = (middle[index] + half, index);
        }
        if (wanted is null || column.Count == 0) return;
        // What was pushed down is shared by all, so that the column stands about the middle of what it wants.
        var pushed = 0f;
        foreach (var index in column) pushed += (middle[index] - wanted[index]) / column.Count;
        foreach (var index in column) middle[index] -= pushed;
    }
}
