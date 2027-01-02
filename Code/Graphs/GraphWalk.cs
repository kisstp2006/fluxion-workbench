// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;

namespace Fluxion.Workbench.Graphs;

/// <summary>On which cards a machine stands while it runs, how far it is with each, and the arrow it went along last. Whoever watches the machine tells it here, and the sheet draws it over the cards.
/// <code>
/// walk.Stand([new("run", 0.64f)]);
/// walk.Went(new(new("idle", "0", IsOutput: true), new("run", "", IsOutput: false)));
/// </code></summary>
/// <param name="seconds">Another clock than the computer's.</param>
public sealed class GraphWalk(Func<double>? seconds = null)
{
    /// <summary>In seconds: how long an arrow that was gone along fades.</summary>
    internal const double Fades = 0.9;

    private readonly Func<double> _seconds = seconds ?? (static () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
    private readonly List<(GraphWire Arrow, double At)> _went = [];
    private bool _isTold;

    /// <summary>Raised once after something of it became another, until that was drawn.</summary>
    internal event Action? Changed;

    /// <summary>The cards it is on now, each with how far it is through what the card does: from 0 to 1, or less than 0 where that cannot be told.</summary>
    public IReadOnlyList<(string Card, float Share)> At { get; private set; } = [];

    public void Stand(IReadOnlyList<(string Card, float Share)> at)
    {
        if (At.SequenceEqual(at)) return;
        At = at;
        Tell();
    }

    public void Went(GraphWire arrow)
    {
        _went.RemoveAll(each => each.Arrow == arrow);
        _went.Add((arrow, _seconds()));
        Tell();
    }

    /// <summary>The arrows that are still lit, with how brightly.</summary>
    public IReadOnlyList<(GraphWire Arrow, float Light)> Lit()
    {
        _isTold = false;
        var now = _seconds();
        _went.RemoveAll(each => now - each.At >= Fades);
        return [.. _went.Select(each => (each.Arrow, (float)(1 - (now - each.At) / Fades)))];
    }

    private void Tell()
    {
        if (_isTold) return;
        _isTold = true;
        Changed?.Invoke();
    }
}
