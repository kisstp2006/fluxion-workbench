// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>What the rows of a kind make, each made once, when it is first asked for: pages, sections, tools. What a plugin gave goes with
/// it, and what threw is left out until its plugin is started anew.
/// <code>foreach (var page in _pages.All) if (PluginCalls.Ask(page, "saying whether it fits", false, page.Fits)) …</code></summary>
/// <typeparam name="TRow">The attribute of the rows.</typeparam>
/// <param name="which">Which of the rows are meant; all where it is left out.</param>
public sealed class RowObjects<TRow, T>(IEditorContext editor, Func<PluginRow, bool>? which = null) : IDisposable where TRow : RowAttribute where T : class
{
    private readonly Dictionary<PluginRow, T?> _made = [];

    /// <summary>In the order of the rows.</summary>
    public IEnumerable<T> All => Of(which);

    /// <summary>Those of some of the rows alone.</summary>
    public IEnumerable<T> Of(Func<PluginRow, bool>? some)
    {
        var rows = editor.Rows<TRow>();
        if (_made.Count > 0 && _made.Keys.Any(row => !rows.Contains(row)))
            foreach (var gone in _made.Keys.Except(rows).ToList())
                if (_made.Remove(gone, out var left)) LetGo(left);
        foreach (var row in rows)
        {
            if (some?.Invoke(row) == false) continue;
            if (!_made.TryGetValue(row, out var made)) _made[row] = made = editor.Make<T>(row);
            if (made is not null && !PluginCalls.IsLeftOut(made)) yield return made;
        }
    }

    private static void LetGo(T? made)
    {
        if (made is IDisposable gone) PluginCalls.Do(gone, "being let go of", gone.Dispose);
    }

    public void Dispose()
    {
        foreach (var made in _made.Values) LetGo(made);
        _made.Clear();
    }
}
