// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Editor.Api;
using Fluxion.Workbench.Graphs;

namespace Fluxion.Editor.GraphPages;

/// <summary>How each sheet of a kind of graph was looked at last, and the nodes that a person marked with a star. A plugin has it as a service of its own:
/// <code>
/// [Service]
/// public sealed class PotionSights(IProject? project = null) : GraphSights(project, "potion-graphs.json");
/// </code></summary>
/// <param name="fileName">What it is kept in, in the editor's own folder for the project: a name that no other plugin has.</param>
public abstract class GraphSights(IProject? project, string fileName)
{
    private sealed class Everything
    {
        /// <summary>By the graphs' paths from the project's folder.</summary>
        public Dictionary<string, string> Sights { get; init; } = [];
        public List<string> Favourites { get; init; } = [];
    }

    private readonly KeptOfProject<Everything> _kept = new(project, fileName);

    /// <param name="sheet">The graph's path from the project's folder, and behind it which of its sheets it is.</param>
    public GraphSight Of(string sheet) => _kept.Value.Sights.TryGetValue(sheet, out var kept) ? GraphSight.Of(kept) : new();

    public void Keep(string sheet, GraphSight sight)
    {
        ArgumentNullException.ThrowIfNull(sight);
        if (sight.ToString() is var now && _kept.Value.Sights.GetValueOrDefault(sheet) == now) return;
        _kept.Value.Sights[sheet] = now;
        _kept.Save();
    }

    /// <summary>The graph's file has another path: how its sheets were looked at goes with it.</summary>
    public void Move(string from, string to)
    {
        var sights = _kept.Value.Sights;
        foreach (var sheet in sights.Keys.Where(sheet => sheet == from || sheet.StartsWith(from + AssetDatabase.PartSeparator, StringComparison.Ordinal)).ToArray())
        {
            sights.Remove(sheet, out var sight);
            sights[to + sheet[from.Length..]] = sight!;
        }
        _kept.Save();
    }

    /// <summary>The nodes with a star, by the ids of their offers, in the order they were given it.</summary>
    public IReadOnlyList<string> Favourites => _kept.Value.Favourites;

    /// <summary>Gives a node its star, or takes it.</summary>
    public void Turn(string node)
    {
        if (!_kept.Value.Favourites.Remove(node)) _kept.Value.Favourites.Add(node);
        _kept.Save();
    }
}
