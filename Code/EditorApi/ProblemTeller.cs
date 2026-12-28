// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>Says what a plugin's finders found to whoever lists problems, at the window's next turn, and once more when that is another one from then on. So the plugin
/// works as well where nobody lists them, and is not started anew when the list comes or goes. It goes with the plugin, and what it said with it.
/// <code>private readonly ProblemTeller _problems = new(editor, shell);</code></summary>
public sealed class ProblemTeller : IDisposable
{
    private readonly IEditorContext _editor;
    private readonly Shell _shell;
    private readonly Lock _guard = new();
    /// <summary>What each finder said last, but for those that found nothing.</summary>
    private readonly Dictionary<string, IReadOnlyList<Problem>> _found = new(StringComparer.Ordinal);
    /// <summary>The finders that said something since it was passed on.</summary>
    private readonly HashSet<string> _news = new(StringComparer.Ordinal);
    private IProblems? _list;
    private bool _isWaiting, _isGone;

    public ProblemTeller(IEditorContext editor, Shell shell)
    {
        (_editor, _shell) = (editor, shell);
        shell.Plugins.Changed += PassOnSoon;
        editor.Own(this);
    }

    /// <summary>As <see cref="IProblems.Set"/>; on any thread.</summary>
    public void Set(string finder, params IReadOnlyList<Problem> problems)
    {
        lock (_guard)
        {
            if (problems.Count > 0) _found[finder] = problems;
            else if (!_found.Remove(finder)) return;
            _news.Add(finder);
        }
        PassOnSoon();
    }

    private void PassOnSoon()
    {
        lock (_guard)
        {
            if (_isWaiting || _isGone) return;
            _isWaiting = true;
        }
        _shell.Post(PassOn);
    }

    private void PassOn()
    {
        if (_isGone) return;
        // Asked at a turn of its own, it is no use that the plugin would be started anew for.
        var list = _editor.FindService<IProblems>();
        (string Finder, IReadOnlyList<Problem> Problems)[] told;
        lock (_guard)
        {
            _isWaiting = false;
            told = [.. (list == _list ? _news : (IEnumerable<string>)_found.Keys).Select(finder => (finder, _found.GetValueOrDefault(finder) ?? []))];
            _news.Clear();
        }
        _list = list;
        foreach (var (finder, problems) in told) list?.Set(finder, problems);
    }

    public void Dispose()
    {
        if (_isGone) return;
        _isGone = true;
        _shell.Plugins.Changed -= PassOnSoon;
        // A finder goes before this does: what it took back last is not passed on yet.
        lock (_guard)
            foreach (var finder in _found.Keys.Union(_news)) _list?.Set(finder);
    }
}
