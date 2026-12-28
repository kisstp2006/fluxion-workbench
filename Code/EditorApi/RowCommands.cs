// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;
using Fluxion.Workbench.Commands;

namespace Fluxion.Editor.Api;

/// <summary>The commands that a plugin makes of rows which any plugin may bring, as one for each thing that can be added: they come and go with those rows, and with the
/// plugin that makes them.</summary>
public sealed class RowCommands<TKind> : IDisposable where TKind : RowAttribute
{
    private readonly IEditorContext _editor;
    private readonly Shell _shell;
    private readonly Func<PluginRow, IEnumerable<Command>> _commandsOf;
    private PluginRow[] _rows = [];
    private IDisposable? _commands;
    private bool _isGone;

    public RowCommands(IEditorContext editor, Shell shell, Func<PluginRow, IEnumerable<Command>> commandsOf)
    {
        (_editor, _shell, _commandsOf) = (editor, shell, commandsOf);
        shell.Plugins.Changed += Follow;
        editor.Own(this);
        Follow();
    }

    private void Follow()
    {
        if (_isGone) return;
        PluginRow[] rows = [.. _editor.Rows<TKind>()];
        if (rows.SequenceEqual(_rows)) return;
        _rows = rows;
        _commands?.Dispose();
        _commands = _shell.Commands.AddAll([.. rows.SelectMany(_commandsOf)]);
    }

    public void Dispose()
    {
        if (_isGone) return;
        _isGone = true;
        _shell.Plugins.Changed -= Follow;
        _commands?.Dispose();
    }
}
