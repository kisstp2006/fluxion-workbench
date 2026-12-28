// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Commands;

/// <summary>Whether a command can be done now, is ticked in menus, or does not stand in menus and in the title for now, as one
/// that another takes the place of. A hidden one still runs from its keys. One that is said to be an icon alone has no word beside it
/// in the title.</summary>
[Flags]
public enum CommandState { CannotRun = 0, CanRun = 1, Ticked = 2, Hidden = 4, IconAlone = 8 }

/// <summary>Something a person can have done, from a menu, a key, a button or by its name.</summary>
public sealed class Command(string id, string title, Action run)
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public string? Tip { get; init; }
    public string? Icon { get; init; }
    /// <summary>The keys that do it unless a set of keys says otherwise.</summary>
    public IReadOnlyList<Chord> Keys { get; init; } = [];
    /// <summary>The place those keys count in.</summary>
    public string In { get; init; } = KeyMap.Everywhere;
    /// <summary>The whole id of the command whose act this is in its own place, as deleting is for files what it is for things: it has that one's keys
    /// there unless a set of keys says otherwise, and does it from the menus while its place is in front.</summary>
    public string? SameAs { get; init; }
    public IReadOnlyList<string> Menus { get; init; } = [];
    public string Group { get; init; } = "";
    public int Order { get; init; }
    /// <summary>It is not found by searching.</summary>
    public bool Unlisted { get; init; }
    /// <summary>The id it had before; null for none.</summary>
    public string? Formerly { get; init; }
    /// <summary>Its keys are the window's even while all others go to another program within it (<see cref="CommandAttribute.IsKept"/>).</summary>
    public bool IsKept { get; init; }
    /// <summary>The plugin it is of; empty for the program itself.</summary>
    public string PluginId { get; init; } = "";

    internal Action Action { get; } = run;
    /// <summary>Whether it can be done now; it always can where nothing says so.</summary>
    public Func<CommandState>? Asked { get; init; }
}
