# Fluxion Workbench

The window of a tool that is made of plugins, and what the writer of a plugin for the Fluxion editor works with. C#, .NET 10, Windows.

| Project | What it is |
|---|---|
| `Code/Workbench` | `Fluxion.Workbench`: a window with docked panels, commands, menus, keys, settings, themes, and the widgets panels are drawn with. It knows no scene and no asset, so any tool can stand on it. |
| `Code/EditorApi` | `Fluxion.Editor.Api`: the project, open scenes, what is picked, assets, views with their tools and handles, fields, problems, output and play, as interfaces and rows. |
| `Code/Curves`, `Code/Graphs` | Two sheets that know no file: values that change along a line, and nodes with their wires. |
| `Code/GraphPages` | `Fluxion.Editor.GraphPages`: the page around the sheets of a document that is nodes, for plugins that have a kind of graph. |
| `Data` | Themes, sets of keys and layouts. It is a plugin without code, and lies beside each program as `Basics`. |
| `UnitTests` | One program: all tests, or those whose names it is given. |

It stands on the engine's `Fluxion.Core`, its interface plugin and its plugin kernel, and lies beside them:

```
deps/fluxion-engine
deps/fluxion-workbench
deps/fluxion-ui, fluxion-platform, …
```

```
dotnet build Fluxion.Workbench.slnx -c Release
```

`FluxionDeps` (the folder of the repositories) and `FluxionEngine` (another checkout of the engine) may be set in the environment or with `-p:`. Both end with a `/`.

## A plugin

```csharp
[EditorPlugin("acme.notes", Title = "Notes")]
[Menu("notes", Title = "Notes", In = "bar")]
[SettingPage("page", Title = "Notes"), Setting("lines", Title = "Lines", Of = SettingShape.Whole, Default = "20", Least = 1, Most = 200, Page = "page")]
public sealed class NotesPlugin : EditorPlugin;

[Panel("list", Title = "Notes", Icon = "text", Home = DockHome.Right)]
public sealed class NotesPanel : Panel
{
    public override void Draw(PanelUi ui) => ui.Text("Nothing yet");
}

public sealed class NotesCommands(SettingStore settings)
{
    [Command("clear", Title = "Clear all notes", Keys = "Ctrl+Alt+N", Menu = "notes")]
    public void Clear() { … }

    [CommandState("clear")]
    public CommandState CanClear() => CommandState.CanRun;
}
```

The build reads the attributes into the plugin's card, so menus, keys and settings are there before any of its code is loaded. The words of `Title` are English until a file `words/en.json` or another language's says otherwise: `clear.title`, `clear.tip`.

## Everything is data

- **Themes** say only what differs from their `base`. `accent` is the one strong colour, `tint` (0 to 100) how much of it the grounds take on, `tinted` which colours are such grounds, and `withAccent` which turn when a person takes another accent. A plugin may add names of its own, as `dialogue.answer`. Whatever the accent, words keep a contrast of 4.5 to 1; a test holds it.
- **Sets of keys** name commands by places: `view.tiles` is asked before `view`, and `everywhere` last. `null` takes a key away. Acts of the mouse stand among them: `Alt+LeftDrag`, `Wheel`.
- **Layouts** are rows, columns and stacks of panels' ids. The id of a panel whose plugin is off keeps its place.
- **Settings** lie in a file of the project, of the user and of plugins; the nearest that has a value wins, and only what differs is written. A change made to the file from outside is taken in.

## Licence

MIT OR Apache-2.0, at your choice.
