// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench;
using Fluxion.Workbench.Commands;

namespace WidgetSheet;

/// <summary>Commands, menus, and what stands at the window's foot.</summary>
public sealed class SheetCommands(Shell shell)
{
    private bool _plays, _pauses;

    [Command("play", Keys = "F5", Menu = "fluxion.title", Order = 1, Icon = "PlayButton")]
    public void Play() => _plays = !_plays;

    [CommandState("play")]
    public CommandState PlayState() => CommandState.CanRun;

    [Command("pause", Keys = "F6", Menu = "fluxion.title", Order = 2, Icon = "Versions")]
    public void Pause() => _pauses = !_pauses;

    [CommandState("pause")]
    public CommandState PauseState() => _pauses ? CommandState.CanRun | CommandState.Ticked : CommandState.CanRun;

    [Command("save", Keys = "Ctrl+S", Menu = "sheet.file", Order = 1, Icon = "Floppy")]
    public void Save() => shell.Notify(shell.Words["sheet.saved"], NoticeKind.Done);

    [Command("wipe", Menu = "sheet.file", Group = "2", Icon = "Trash")]
    public async void Wipe()
    {
        var answer = await shell.Ask(new(shell.Words["sheet.wipe.ask"], shell.Words["sheet.wipe.why"], shell.Words["sheet.no"], shell.Words["sheet.yes"]) { IsDanger = true });
        if (answer == 1) shell.Notify(shell.Words["sheet.wiped"], NoticeKind.Warning);
    }

    [Command("fail", Menu = "sheet.edit")]
    public void Fail() => throw new InvalidOperationException("it was asked to fail");

    [Status("picked", AtRight = true, Order = 1)]
    public string Picked() => shell.Words.Say("sheet.picked.text", ("count", 1));

    [Status("frame", AtRight = true, Order = 2)]
    public string Frame() => $"{shell.LastFrameSeconds * 1000:0.0} ms";
}

[Menu("file", In = "bar", Order = 1)]
public sealed class FileMenu;

[Menu("edit", In = "bar", Order = 2)]
public sealed class EditMenu;
