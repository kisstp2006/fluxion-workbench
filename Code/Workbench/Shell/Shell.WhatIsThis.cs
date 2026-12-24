// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Platform;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench;

/// <summary>Says of anything on the window which plugin it is of: with a click while its keys are held, or with the next click
/// after its command.</summary>
public sealed partial class Shell
{
    private const string WhatIsThisCommand = "fluxion.shell.what-is-this", PluginsPage = "fluxion.plugins.page";

    /// <summary>The next click asks, and does nothing else.</summary>
    private bool _asksNext;

    /// <summary>Opens the settings at a page, by the whole id of its row.</summary>
    /// <param name="sought">What on it is to be looked at: a setting's id, or whatever the page knows by one.</param>
    public void ShowSettings(string page, string? sought = null)
    {
        if (Open(Pages.SettingsPanel.Id) is Pages.SettingsPanel settings) settings.Show(page, sought);
    }

    /// <summary>Whether a press only asks what is under it, which it then says.</summary>
    private bool AsksWhatIsThis(MouseButton button, bool down, Mods held)
    {
        if (!down || button != MouseButton.Left) return false;
        if (!_asksNext && Keys.Map.Find(new Chord(PointerAct.LeftClick, held)) != WhatIsThisCommand) return false;
        _asksNext = false;
        TellWhatIsThis();
        return true;
    }

    private void TellWhatIsThis()
    {
        if (_ui.OwnerAtPointer is not { } owner)
        {
            _ui.ShowMenu([new(Words["fluxion.shell.of-the-window"], null) { Icon = Icons.Window, Enabled = false }]);
            return;
        }
        // A row's id begins with that of its plugin.
        var plugin = Plugins.All.Where(card => owner.Id == card.Id || owner.Id.StartsWith(card.Id + ".", StringComparison.Ordinal)).MaxBy(card => card.Id.Length);
        List<MenuItem> told = [new(owner.Title, null) { Enabled = false }];
        if (plugin is not null) told.Add(new(Words.Say("fluxion.shell.of-plugin", ("plugin", plugin.Title)), () => ShowSettings(PluginsPage, plugin.Id)) { Icon = Icons.GridCirclesAdd });
        told.Add(new(Words.Say("fluxion.shell.copy-id", ("id", owner.Id)), () => Clipboard = owner.Id) { Icon = Icons.ClipboardCopy });
        _ui.ShowMenu(told);
    }
}
