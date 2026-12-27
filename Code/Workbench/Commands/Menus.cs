// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;

namespace Fluxion.Workbench.Commands;

/// <summary>An entry of a menu: a command, or a menu of its own with entries.</summary>
/// <param name="StartsGroup">A line stands above it.</param>
public sealed record MenuEntry(string Id, string Title, string? Icon, Command? Command, IReadOnlyList<MenuEntry> Entries, bool StartsGroup)
{
    /// <summary>The row that makes entries for this place each time the menu is opened; null for one that is always the same.</summary>
    public PluginRow? Made { get; init; }
}


/// <summary>Makes menus from the rows of the plugins and from what commands say of themselves.</summary>
public static class Menus
{
    /// <summary>The menu bar of the window.</summary>
    public const string Bar = "bar";

    private sealed record Loose(string Group, int Order, MenuEntry Entry);

    /// <summary>What stands in a menu now, menus without any entry left out.</summary>
    /// <param name="menu">The whole id of a menu, or <see cref="Bar"/>.</param>
    public static IReadOnlyList<MenuEntry> Of(string menu, IEditorContext editor, CommandTable commands, Words words) =>
        commands.MenusMade.TryGetValue(menu, out var made) ? made : commands.MenusMade[menu] = Of(menu, [.. editor.Rows<MenuAttribute>()], [.. editor.Rows<MenuItemsAttribute>()], commands, words, []);

    /// <summary>Where a command stands in the menu bar, as "Add, Shapes"; null for one that is not there.</summary>
    /// <param name="menus">The rows of all menus.</param>
    public static string? PlaceOf(Command command, IReadOnlyList<PluginRow> menus, Words words)
    {
        var entries = menus.Where(row => row.Text("command") is { } named && CommandTable.Whole(row, named) == command.Id).Select(InOf);
        return command.Menus.Concat(entries).Select(menu => Path(menu, menus.Count)).FirstOrDefault(static path => path is { Length: > 0 });

        // The steps are counted, as a menu in itself would never end.
        string? Path(string? menu, int stepsLeft)
        {
            if (menu == Bar) return "";
            if (stepsLeft == 0 || menus.FirstOrDefault(row => row.Id == menu) is not { } row || Path(InOf(row), stepsLeft - 1) is not { } above) return null;
            return above.Length == 0 ? row.Title(words) : above + ", " + row.Title(words);
        }

        static string? InOf(PluginRow row) => row.Text("in") is not { } within ? null : within == Bar ? Bar : CommandTable.Whole(row, within);
    }

    private static IReadOnlyList<MenuEntry> Of(string menu, IReadOnlyList<PluginRow> rows, IReadOnlyList<PluginRow> made, CommandTable commands, Words words, HashSet<string> open)
    {
        // A menu in itself would never end.
        if (!open.Add(menu)) return [];
        var loose = new List<Loose>();
        foreach (var row in rows.Where(IsIn))
        {
            var command = row.Text("command") is { } named ? commands.Find(CommandTable.Whole(row, named)) : null;
            var entries = row.Text("command") is null ? Of(row.Id, rows, made, commands, words, open) : [];
            if (command is null && entries.Count == 0) continue;
            loose.Add(new(row.Text("group") ?? "", row.Order, new(row.Id, command?.Title ?? row.Title(words), row.Icon ?? command?.Icon, command, entries, false)));
        }
        loose.AddRange(made.Where(IsIn).Select(row => new Loose(row.Text("group") ?? "", row.Order, new(row.Id, "", null, null, [], false) { Made = row })));
        loose.AddRange(commands.All.Where(command => command.Menus.Contains(menu))
            .Select(command => new Loose(command.Group, command.Order, new(command.Id, command.Title, command.Icon, command, [], false))));
        open.Remove(menu);
        var sorted = loose.OrderBy(each => each.Group, StringComparer.Ordinal).ThenBy(each => each.Order).ToArray();
        return [.. sorted.Select((each, index) => each.Entry with { StartsGroup = index > 0 && sorted[index - 1].Group != each.Group })];

        bool IsIn(PluginRow row) => row.Text("in") is { } within && (within == menu || CommandTable.Whole(row, within) == menu);
    }
}
