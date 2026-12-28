// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>A service of another plugin that this one listens to and does as well without. One asked for in a constructor has the whole plugin started anew when it comes or goes; this
/// one is only listened to, and another one that comes in its place is from then on. It goes with the plugin.
/// <code>_assets = new(editor, shell, assets => assets.Changed += Look, assets => assets.Changed -= Look);</code>
/// What is only called now and then needs none of this: <c>editor.FindService&lt;ICodeEditor&gt;()?.Open(place)</c>.</summary>
public sealed class FollowedService<T> : IDisposable where T : class
{
    private readonly IEditorContext _editor;
    private readonly Shell _shell;
    private readonly Action<T>? _follow, _leave;
    private readonly Action? _changed;
    private bool _isGone;

    /// <param name="follow">Begins to listen to one, once all plugins are started.</param>
    /// <param name="leave">Ends it, when that one goes or the plugin itself does.</param>
    /// <param name="changed">Looks again at what was read from it: <see cref="Now"/> is another one, or none. Not told when the plugin itself goes.</param>
    public FollowedService(IEditorContext editor, Shell shell, Action<T>? follow = null, Action<T>? leave = null, Action? changed = null)
    {
        (_editor, _shell, _follow, _leave, _changed) = (editor, shell, follow, leave, changed);
        shell.Plugins.Changed += Look;
        editor.Own(this);
        editor.WhenReady(Look);
    }

    /// <summary>Null where nobody gives it now, and until all plugins are started.</summary>
    public T? Now { get; private set; }

    private void Look()
    {
        if (_isGone || _editor.FindService<T>() is var now && ReferenceEquals(now, Now)) return;
        if (Now is { } before) _leave?.Invoke(before);
        Now = now;
        if (now is not null) _follow?.Invoke(now);
        _changed?.Invoke();
    }

    public void Dispose()
    {
        if (_isGone) return;
        _isGone = true;
        _shell.Plugins.Changed -= Look;
        if (Now is { } last) _leave?.Invoke(last);
        Now = null;
    }
}
