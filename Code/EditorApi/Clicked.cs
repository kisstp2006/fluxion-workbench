// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>What a click picks where things lie behind each other and are parts of others.</summary>
public static class Clicked
{
    /// <summary>The whole that the nearest thing belongs to; with a further click at the same place that thing itself, and then in the same way what lies behind it.</summary>
    /// <param name="seen">What is seen there, the nearest first, each with what it belongs to: itself where that is nothing.</param>
    /// <param name="last">What the click before picked at the same place; null for the first one there.</param>
    /// <returns>Null where nothing is seen.</returns>
    public static T? Next<T>(IEnumerable<(T Whole, T Thing)> seen, T? last) where T : struct
    {
        T[] all = [.. seen.SelectMany(hit => (T[])[hit.Whole, hit.Thing]).Distinct()];
        return all.Length == 0 ? null : all[((last is { } known ? Array.IndexOf(all, known) : -1) + 1) % all.Length];
    }
}
