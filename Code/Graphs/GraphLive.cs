// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

/// <summary>What a graph does while it runs. Whoever has the graph tells it as often as it likes, on the window's thread: what ran lights up and fades, and nothing is laid out for it.
/// <code>
/// live.Ran("open", times: 3);
/// live.Took(wire);
/// live.Say(new("key", "has", IsOutput: true), new("yes"));
/// live.Held = new("open") { Buttons = [new("Go on", GoOn), new("Step", Step)] };
/// </code></summary>
/// <param name="seconds">Another clock than the computer's.</param>
public sealed class GraphLive(Func<double>? seconds = null)
{
    /// <summary>In seconds: how long something that ran stays as bright as it was, so that what runs each frame is always lit, and how long it fades after that.</summary>
    internal const double Stays = 0.25, Fades = 0.8;
    /// <summary>Over so many seconds it is counted how often something runs.</summary>
    private const double Counted = 1;

    /// <summary>When something ran last and how often: the count goes on in <paramref name="Now"/> since <paramref name="Since"/>, and <paramref name="Rate"/> is that of the time before.</summary>
    private readonly record struct Runs(double Last, long All, double Since, long Now, double Rate);

    private readonly Func<double> _seconds = seconds ?? (static () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
    private readonly Dictionary<string, Runs> _nodes = [];
    private readonly Dictionary<GraphWire, Runs> _wires = [];
    private readonly Dictionary<GraphEnd, LiveValue> _values = [];
    /// <summary>The nodes at which something waits, or did: until when. Endless for one at which it still does.</summary>
    private readonly Dictionary<string, double> _waits = [];
    private bool _isTold;

    /// <summary>Raised once after something of it became another, until that was drawn.</summary>
    internal event Action? Changed;
    /// <summary>Raised when another node is held, or none.</summary>
    internal event Action? HeldChanged;

    /// <summary>A node ran, as often as is said since it was told the last time.</summary>
    public void Ran(string node, int times = 1) => Count(_nodes, node, times);

    /// <summary>What runs took a wire, or a value went through it.</summary>
    public void Took(GraphWire wire, int times = 1) => Count(_wires, wire, times);

    /// <summary>All the nodes at which something waits now, whenever that began: they are lit until it goes on, and fade then.</summary>
    public void WaitAt(IReadOnlyCollection<string> nodes)
    {
        var now = _seconds();
        string[] gone = [.. _waits.Where(each => double.IsPositiveInfinity(each.Value) && !nodes.Contains(each.Key)).Select(static each => each.Key)];
        string[] came = [.. nodes.Where(node => !double.IsPositiveInfinity(_waits.GetValueOrDefault(node)))];
        foreach (var node in gone) _waits[node] = now;
        foreach (var node in came) _waits[node] = double.PositiveInfinity;
        if (gone.Length + came.Length > 0) Tell();
    }

    /// <summary>What went last through a socket: through an output, or into an input that no wire comes to. Null where that is no longer known.</summary>
    public void Say(GraphEnd end, LiveValue? value)
    {
        if (_values.GetValueOrDefault(end) == value) return;
        if (value is null) _values.Remove(end);
        else _values[end] = value;
        Tell();
    }

    /// <summary>What was said last of a socket; null where nothing was.</summary>
    public LiveValue? Last(GraphEnd end) => _values.GetValueOrDefault(end);

    /// <summary>The node before which the game stands still; null while it goes on.</summary>
    public GraphHeld? Held
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            HeldChanged?.Invoke();
        }
    }

    /// <summary>Nothing of it runs any more.</summary>
    public void Clear()
    {
        _nodes.Clear();
        _wires.Clear();
        _values.Clear();
        _waits.Clear();
        Held = null;
        Tell();
    }

    private void Count<T>(Dictionary<T, Runs> all, T which, int times) where T : notnull
    {
        if (times <= 0) return;
        var now = _seconds();
        var before = all.GetValueOrDefault(which, new(double.NegativeInfinity, 0, now, 0, 0));
        // After a rest it is counted anew.
        if (now - before.Last > Counted) before = before with { Since = now, Now = 0, Rate = 0 };
        var passed = now - before.Since;
        all[which] = passed >= Counted ? new(now, before.All + times, now, times, before.Now / passed) : before with { Last = now, All = before.All + times, Now = before.Now + times };
        // What is still as bright as it can be looks as it did.
        if (now - before.Last > Stays) Tell();
    }

    private void Tell()
    {
        if (_isTold) return;
        _isTold = true;
        Changed?.Invoke();
    }

    // ---- As the sheet draws it

    internal double Now => _seconds();

    /// <summary>It is about to be drawn as it is now.</summary>
    internal void Seen() => _isTold = false;

    internal IReadOnlyDictionary<GraphEnd, LiveValue> Values => _values;

    /// <summary>All nodes, and then all wires, that are lit now: how bright, from 0 to 1, and in how many seconds that is another. Those that have faded are left out.</summary>
    internal IEnumerable<(string Node, float Strength, double Waits)> LitNodes(double now) =>
        Lit(_nodes.Select(each => (each.Key, Math.Max(each.Value.Last, _waits.GetValueOrDefault(each.Key, double.NegativeInfinity)))).Concat(_waits.Where(each => !_nodes.ContainsKey(each.Key)).Select(static each => (each.Key, each.Value))), now);
    internal IEnumerable<(GraphWire Wire, float Strength, double Waits)> LitWires(double now) => Lit(_wires.Select(static each => (each.Key, each.Value.Last)), now);

    /// <param name="all">When each was at its brightest last.</param>
    private static IEnumerable<(T Which, float Strength, double Waits)> Lit<T>(IEnumerable<(T Which, double Last)> all, double now)
    {
        foreach (var (which, last) in all)
        {
            var fading = now - last - Stays;
            if (fading < Fades) yield return (which, fading <= 0 ? 1 : (float)(1 - fading / Fades), Math.Max(0, -fading));
        }
    }

    /// <summary>How often a node ran, or a wire was taken, and how often in a second now.</summary>
    public (long All, double Rate) RunsOf(string node) => _nodes.TryGetValue(node, out var runs) ? RateOf(runs) : default;
    public (long All, double Rate) RunsOf(GraphWire wire) => _wires.TryGetValue(wire, out var runs) ? RateOf(runs) : default;

    private (long All, double Rate) RateOf(Runs runs)
    {
        var now = _seconds();
        return (runs.All, now - runs.Last > Counted ? 0 : runs.Rate > 0 ? runs.Rate : runs.Now / Math.Max(Counted, now - runs.Since));
    }
}

/// <summary>What went through a socket last, as it is shown.</summary>
/// <param name="Words">As "yes" or "3.2 m", in full: it is cut where it has no room.</param>
public sealed record LiveValue(string Words)
{
    /// <summary>A colour, shown as such before the words.</summary>
    public Color? Color { get; init; }
    /// <summary>The thing that it is, as whoever has the graph knows it: a click on its name asks <see cref="IGraphHost.OpenThing"/>.</summary>
    public string? Thing { get; init; }
    public string? Icon { get; init; }
}

/// <summary>A node before which the game stands still.</summary>
public sealed record GraphHeld(string Node)
{
    /// <summary>What stands on its plate; "Stopped here" where it is left out.</summary>
    public string? Words { get; init; }
    public IReadOnlyList<MenuItem> Buttons { get; init; } = [];
}
