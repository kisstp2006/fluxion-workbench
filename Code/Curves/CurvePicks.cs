// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections;

namespace Fluxion.Workbench.Curves;

/// <summary>A key by its curve and its place among the keys of that.</summary>
public readonly record struct CurvePick(string Curve, int Key);

/// <summary>Keys that are picked, by their curves, each in order. It stays as it is: where others are picked there is another one.</summary>
internal sealed class CurvePicks : IReadOnlyCollection<CurvePick>
{
    public static CurvePicks None { get; } = new(Enumerable.Empty<CurvePick>());

    private readonly Dictionary<string, int[]> _keys;

    public CurvePicks(IEnumerable<CurvePick> picks) : this(picks.GroupBy(static pick => pick.Curve, static pick => pick.Key)) { }

    public CurvePicks(IEnumerable<IGrouping<string, int>> keys)
    {
        _keys = keys.ToDictionary(static group => group.Key, static group => group.Distinct().Order().ToArray());
        Count = _keys.Values.Sum(static each => each.Length);
    }

    public int Count { get; }
    /// <summary>The ids of the curves that have any.</summary>
    public IEnumerable<string> Curves => _keys.Keys;

    /// <summary>The picked keys of a curve.</summary>
    public int[] Of(string curve) => _keys.GetValueOrDefault(curve, []);

    public bool Has(string curve, int key) => Array.BinarySearch(Of(curve), key) >= 0;
    public bool Has(CurvePick pick) => pick.Curve is not null && Has(pick.Curve, pick.Key);

    public bool IsAs(CurvePicks other) => Count == other.Count && _keys.All(each => other.Of(each.Key).AsSpan().SequenceEqual(each.Value));

    public IEnumerator<CurvePick> GetEnumerator() => _keys.SelectMany(static each => each.Value.Select(key => new CurvePick(each.Key, key))).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
