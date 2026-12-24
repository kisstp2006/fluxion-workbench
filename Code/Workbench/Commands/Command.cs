// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Commands;

/// <summary>Whether a command can be done now, and is ticked in menus.</summary>
[Flags]
public enum CommandState { CannotRun = 0, CanRun = 1, Ticked = 2 }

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
    public IReadOnlyList<string> Menus { get; init; } = [];
    public string Group { get; init; } = "";
    public int Order { get; init; }
    /// <summary>It is not found by searching.</summary>
    public bool Unlisted { get; init; }
    /// <summary>The plugin it is of; empty for the program itself.</summary>
    public string PluginId { get; init; } = "";

    internal Action Action { get; } = run;
    internal Func<CommandState>? Asked { get; init; }
}
