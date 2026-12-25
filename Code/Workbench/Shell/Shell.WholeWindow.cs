// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench;

/// <summary>One stack over all the others: the one a person gave the whole window, or one that shows a page made for it, as
/// the settings.</summary>
public sealed partial class Shell
{
    private const string FullWindowCommand = "fluxion.shell.full-window";

    /// <summary>The stack that was given the whole window.</summary>
    private DockStack? _whole;
    /// <summary>The pages made for the whole window that a person has beside the other panels all the same.</summary>
    private readonly HashSet<DockTab> _besideOthers = [];

    /// <summary>The stack that is drawn alone; null while all are.</summary>
    private DockStack? StackAlone
    {
        get
        {
            if (_whole is not null && !(_whole.Tabs.Count > 0 && Layout.Stacks.Contains(_whole))) _whole = null;
            return _whole ?? Layout.Stacks.FirstOrDefault(stack => stack.Active is { } tab && Fills(tab));
        }
    }

    private bool Fills(DockTab tab) => FillsWindow(tab.Panel) && !_besideOthers.Contains(tab);
    private bool FillsWindow(string panel) => _ownPanels.TryGetValue(panel, out var own) ? own.FillsWindow : Editor.FindRow(panel)?.Yes("fillsWindow") == true;

    /// <summary>Whether what stands in the window is a page before anything is open, so that the title offers nothing.</summary>
    private bool IsAtFrontPage => Layout.Stacks.Any(stack => stack.Active is { } tab && Editor.FindRow(tab.Panel)?.Yes("frontPage") == true) && StackAlone is null;

    /// <summary>Gives a stack the whole window, or all stacks their places again.</summary>
    private void SwitchWhole(DockStack? stack)
    {
        if (StackAlone is { } alone)
        {
            _whole = null;
            if (alone.Active is { } page && Fills(page)) _besideOthers.Add(page);
        }
        else if (stack?.Active is not { } page || !_besideOthers.Remove(page)) _whole = stack;
        (_divider, _arrangementIsOld) = (null, true);
        Redraw();
    }

    /// <summary>A panel in another stack than the one that is alone is to be seen: that one gives the window back.</summary>
    private void MakeSeen(DockTab tab)
    {
        if (StackAlone is not { } alone || alone == tab.Stack) return;
        _whole = null;
        if (alone.Active is not { } page || !Fills(page)) return;
        if (alone.Tabs.FirstOrDefault(other => !Fills(other)) is { } other) Layout.Activate(other);
        else _besideOthers.Add(page);
    }

    /// <summary>At the end of the tabs of a stack that has the window: the way back.</summary>
    private void DrawWayBack(PanelUi ui)
    {
        ui.Spring();
        var tip = Commands.Find(FullWindowCommand) is { } command ? TipOf(command) : null;
        using (ui.Row(ui.Shades.TabHeight, padding: 8, grow: false))
            if (ui.Mark("whole.back", Icons.Minimise, ui.Shades.Accent, tip)) SwitchWhole(StackAlone);
    }
}
