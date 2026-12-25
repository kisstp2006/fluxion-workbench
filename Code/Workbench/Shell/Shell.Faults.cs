// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Docking;
using Fluxion.Core.Graphics;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench;

/// <summary>What plugins do wrong, and what of theirs is gone while they are off.</summary>
public sealed partial class Shell
{
    /// <summary>What a plugin is called: in the words of the language where it says one, else as on its card.</summary>
    public string TitleOfPlugin(string id) => Words.Find(id + ".title") ?? CardOf(id)?.Title ?? id;

    /// <summary>Whether a person may switch a plugin off. Only one that came with the program can say of itself that nothing works without
    /// it.</summary>
    public bool MaySwitchOff(string id) => CardOf(id) is { } card && !(card.Place is { Ours: true } && card.Rows.Any(row => row.Kind == StaysOnAttribute.Kind));

    private PluginCard? CardOf(string id) => Plugins.All.FirstOrDefault(card => card.Id == id);

    /// <summary>What was told last of each plugin, and the fault in it.</summary>
    private readonly Dictionary<string, (string Words, string Fault)> _told = [];

    /// <summary>Tells of a fault with the name of the plugin it is of, and offers to switch that off. A plugin has one notice, which says
    /// what went wrong last: all of it stands among the problems.</summary>
    /// <param name="plugin">Null, or an id that no plugin has, for one of the program's own.</param>
    private void TellFault(string? plugin, string fault)
    {
        if (plugin is null || CardOf(plugin) is null)
        {
            Notify(fault, NoticeKind.Fault);
            return;
        }
        var isAgain = _told.TryGetValue(plugin, out var before) && _notices.Exists(notice => notice.Words == before.Words);
        // One that throws again and again is told of once, for as long as that stands there.
        if (isAgain && before.Fault == fault) return;
        if (isAgain) PutAway(before.Words);
        var words = Words.Say(isAgain ? "fluxion.shell.plugin-failed-again" : "fluxion.shell.plugin-failed", ("plugin", TitleOfPlugin(plugin)), ("why", fault));
        _told[plugin] = (words, fault);
        var isOffered = MaySwitchOff(plugin);
        Notify(words, NoticeKind.Fault, isOffered ? Words["fluxion.shell.switch-off"] : null, isOffered ? () => SwitchPlugin(plugin, on: false) : null);
    }

    /// <summary>What is being noted now is told by whoever notes it.</summary>
    [ThreadStatic] private static bool _isTold;

    /// <summary>Puts a fault among the problems of its plugin, that is shown where it happened.</summary>
    private static void Note(Exception fault, string doing)
    {
        _isTold = true;
        try { PluginCalls.Note(fault, doing); }
        finally { _isTold = false; }
    }

    private void Failed(Exception fault)
    {
        Note(fault, "what it does in the window");
        TellFault(PluginCalls.PluginIn(fault), fault.Message);
    }

    private void Failed(Command command, Exception fault)
    {
        Note(fault, command.Id);
        TellFault(command.PluginId, Words.Say("fluxion.shell.failed", ("what", command.Title), ("why", fault.Message)));
    }

    // ---- Panels whose plugin is off

    /// <summary>What the tabs of a panel are called by, whoever gives it now: the id of the first whose place it took or round which it was put. So
    /// a panel that another plugin replaces keeps its tabs and keys, and has them again without that.</summary>
    public string PanelPlace(string panel)
    {
        var passed = new HashSet<string>();
        while (passed.Add(panel) && Editor.FindRow(panel) is { Card: var card } && (card.Id == panel ? card.Replaces ?? card.Wraps : null) is { } place) panel = place;
        return panel;
    }

    /// <summary>The plugin that would give a panel and does not, as it is off, and what its card says of the panel.</summary>
    private (string Plugin, RowCard Row)? OffWith(string panel)
    {
        if (_ownPanels.ContainsKey(panel) || Editor.FindRow(panel) is not null) return null;
        foreach (var card in Plugins.All)
            if (Plugins.Order.States.GetValueOrDefault(card.Id)?.Status == PluginStatus.Off && card.Rows.FirstOrDefault(row => row.Id == panel) is { } row) return (card.Id, row);
        return null;
    }

    /// <summary>A layout to be taken: the tabs by the places of their panels, and those that nobody can fill now put away, to come back to where
    /// they stood.</summary>
    private DockLayout Fitting(DockLayout layout)
    {
        foreach (var tab in layout.Tabs.ToArray())
        {
            if (OffWith(tab.Panel) is not null) layout.Close(tab);
            else tab.Panel = PanelPlace(tab.Panel);
        }
        return layout;
    }

    /// <summary>In place of a panel that failed, or that no plugin gives.</summary>
    private void DrawMissing(PanelUi ui, DockTab tab, OpenPanel open)
    {
        var plugin = open.Fault is null ? OffWith(tab.Panel)?.Plugin : Editor.FindRow(tab.Panel)?.PluginId;
        using (ui.Inset(16, 16, 16, 16))
        using (ui.Column(gap: 10))
        {
            using (ui.Row(gap: 8))
            {
                ui.Icon(Icons.WarningTriangle, open.Fault is null ? ui.Shades.Warning : ui.Shades.Fault);
                ui.Fitting(open.Fault is not null ? Words["fluxion.shell.panel-failed"] : plugin is null ? Words.Say("fluxion.shell.no-panel", ("panel", tab.Panel))
                    : Words.Say("fluxion.shell.is-off", ("plugin", TitleOfPlugin(plugin))), strong: true);
            }
            if (!string.IsNullOrEmpty(open.Fault)) ui.Paragraph(plugin is null ? open.Fault : Words.Say("fluxion.shell.plugin-failed", ("plugin", TitleOfPlugin(plugin)), ("why", open.Fault)));
            if (open.Fault is not null && ui.Button("again", Words["fluxion.shell.try-again"], Icons.Refresh))
            {
                _panels.Remove(tab);
                Dispose(open);
            }
            // Panels are let go of with their plugin, so that waits for the end of the frame.
            if (plugin is null) return;
            if (open.Fault is null && ui.Button("on", Words["fluxion.shell.switch-on"])) Post(() => SwitchPlugin(plugin, on: true));
            if (open.Fault is not null && MaySwitchOff(plugin) && ui.Button("off", Words["fluxion.shell.switch-off"])) Post(() => SwitchPlugin(plugin, on: false));
        }
    }
}
