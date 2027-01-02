// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Docking;

namespace Fluxion.Workbench;

/// <summary>On a panel's class: a panel of the window.
/// <code>[Panel("tree", Title = "Tree", Icon = "list", Home = DockHome.Left)]</code></summary>
public sealed class PanelAttribute(string id) : RowAttribute(id)
{
    /// <summary>Where it first stands.</summary>
    public DockHome Home { get; set; } = DockHome.Middle;
    /// <summary>The whole id of the panel under which it first stands, for one that belongs to it. Where that one is not open, <see cref="Home"/> counts.</summary>
    public string? Below { get; set; }
    /// <summary>It first stands in a stack of its own at the left or right of the window, beside what is at home there: for one that is read while the others are worked with.</summary>
    public bool Apart { get; set; }
    /// <summary>It may be open more than once.</summary>
    public bool Several { get; set; }
    /// <summary>The place its keys are looked up in, as <c>view</c>; its own id where none is given.</summary>
    public string? KeyPlace { get; set; }
    /// <summary>It is opened by something else alone, as a page for one document, and stands in no list of panels.</summary>
    public bool Unlisted { get; set; }
    /// <summary>It is a page as wide as the window: while it is in front the other stacks are not seen.</summary>
    public bool FillsWindow { get; set; }
    /// <summary>It stands there before anything is open: the title then has no menus, buttons and search, whose keys go on working.</summary>
    public bool FrontPage { get; set; }
}

/// <summary>On a method without parameters: something a person can have done, from a menu, a key, a button or by its name.
/// <code>[Command("save", Title = "Save", Keys = "Ctrl+S", Menu = "fluxion.file")]</code></summary>
public sealed class CommandAttribute(string id) : RowAttribute(id)
{
    /// <summary>The keys that do it unless a set of keys says otherwise, several with a space between them: <c>Ctrl+Y Ctrl+Shift+Z</c>.</summary>
    public string? Keys { get; set; }
    /// <summary>Where those keys count: a panel's or mode's place. Everywhere when it is left out.</summary>
    public string? In { get; set; }
    /// <summary>The command whose act this is in its own place, by its whole id: it has that one's keys, and what a menu names is done by this one while
    /// its place is in front. <see cref="Keys"/> count where there is no such command.</summary>
    public string? SameAs { get; set; }
    /// <summary>The menus it stands in, several with a space between them.</summary>
    public string? Menu { get; set; }
    /// <summary>Entries of a menu with the same group stand together, the groups in the order of their names.</summary>
    public string? Group { get; set; }
    /// <summary>It is not found by searching, as one that needs something under the pointer.</summary>
    public bool Unlisted { get; set; }
    /// <summary>The whole id it had before, as of the plugin it was moved from: the keys that a person gave it under that go on counting.</summary>
    public string? Formerly { get; set; }
    /// <summary>Its keys are the window's even while all others go to another program that is worked in within a panel, as a game that is played there:
    /// for the few that hold such a one, end it or leave it.</summary>
    public bool IsKept { get; set; }
}

/// <summary>On a method that gives a <see cref="Commands.CommandState"/>: whether a command can be done now, and is ticked. For a menu of the
/// plugin, whether it is hidden.</summary>
public sealed class CommandStateAttribute(string command) : RowAttribute("")
{
    public string Command { get; } = command;
}

/// <summary>On any class of the plugin: a menu, or with a <see cref="Command"/> an entry for that in a menu.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class MenuAttribute(string id) : RowAttribute(id)
{
    /// <summary>The menu it stands in; <c>bar</c> is the window's own.</summary>
    public string? In { get; set; }
    public string? Command { get; set; }
    public string? Group { get; set; }
}

/// <summary>On a method that gives a list of <see cref="Interface.MenuItem"/>: entries of a menu that are known only as it is opened. They stand together, at the place of the row.
/// <code>[MenuItems("servers", In = "fluxion.play.more", Group = "2")]
/// public IReadOnlyList&lt;MenuItem&gt; Servers() => [.. _servers.Select(server => new MenuItem(server.Name, server.Start))];</code></summary>
public sealed class MenuItemsAttribute(string id) : RowAttribute(id)
{
    /// <summary>The menu they stand in.</summary>
    public string? In { get; set; }
    public string? Group { get; set; }
}

/// <summary>On any class of the plugin: a value a person can choose. The page for it is made from this alone.
/// <code>[Setting("tint", Of = SettingShape.Whole, Default = "50", Least = 0, Most = 100, Page = "look")]</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class SettingAttribute(string id) : RowAttribute(id)
{
    public Settings.SettingShape Of { get; set; }
    public string Default { get; set; } = "";
    public string? Page { get; set; }
    public string? Group { get; set; }
    public double Least { get; set; } = double.NegativeInfinity;
    public double Most { get; set; } = double.PositiveInfinity;
    public double Step { get; set; }
    /// <summary>What stands behind the number, as <c>px</c>.</summary>
    public string? Unit { get; set; }
    /// <summary>What can be chosen, with a space between each. Their words are the setting's id, a dot and the choice.</summary>
    public string? Choices { get; set; }
    /// <summary>They stand side by side and not in a list, for two or three short words.</summary>
    public bool AsButtons { get; set; }
    /// <summary>It counts only after the program is started again.</summary>
    public bool AfterRestart { get; set; }
    /// <summary>The whole id it had before, as of the plugin it was moved from: what a person chose under that goes on counting.</summary>
    public string? Formerly { get; set; }
}

/// <summary>On any class of the plugin: a page of the settings, in the list at their left.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class SettingPageAttribute(string id) : RowAttribute(id)
{
    /// <summary>The page it belongs to, below which it stands.</summary>
    public string? Under { get; set; }
    /// <summary>The setting that switches on all the page is about: it stands beside the title.</summary>
    public string? Switch { get; set; }
    /// <summary>It takes what room there is, as for a table. What stands beside it (<see cref="SettingAsideAttribute"/>) is narrow then, and below it in a small window.</summary>
    public bool Wide { get; set; }
}

/// <summary>On the plugin's class: the program is of no use without it, so it is not to be switched off by a person. It counts for plugins
/// that come with the program alone.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class StaysOnAttribute() : RowAttribute("")
{
    /// <summary>What it is called on the cards.</summary>
    public const string Kind = "staysOn";
}

/// <summary>Draws the field of a setting.</summary>
/// <param name="place">Whose choice it is to be: the user's or the project's.</param>
public delegate void SettingDrawer(Interface.PanelUi ui, Settings.Setting setting, Settings.SettingPlace place);

/// <summary>On a method that is a <see cref="SettingDrawer"/>: draws a setting in place of the usual field of its shape.</summary>
public sealed class SettingFieldAttribute(string setting) : RowAttribute("")
{
    public string Setting { get; } = setting;
}

/// <summary>On a method that gives a text: what is used while a setting for a file or folder is empty, which its field shows then.</summary>
public sealed class SettingHintAttribute(string setting) : RowAttribute("")
{
    public string Setting { get; } = setting;
}

/// <summary>On a method that takes a <see cref="Interface.PanelUi"/>: draws what stands in the middle of the window while nothing is open
/// there, as the ways to begin. The first by its order is asked.</summary>
public sealed class NothingOpenAttribute(string id) : RowAttribute(id);

/// <summary>On a method that takes a <see cref="Interface.PanelUi"/>: draws what stands beside the title of a page of the settings, at the right, as buttons for what is done on all
/// of it.</summary>
public sealed class SettingHeadAttribute(string page) : RowAttribute("")
{
    public string Page { get; } = page;
}

/// <summary>On a method that takes a <see cref="Interface.PanelUi"/>: draws more on a page of the settings, below its fields.</summary>
public sealed class SettingPartAttribute(string page) : RowAttribute("")
{
    public string Page { get; } = page;
}

/// <summary>On a method that takes a <see cref="Interface.PanelUi"/>: draws what stands beside a page of the settings where there is room, as a
/// picture of what they do, in place of how they are written in the file.</summary>
public sealed class SettingAsideAttribute(string page) : RowAttribute("")
{
    public string Page { get; } = page;
}

/// <summary>A file of values for settings, others' too, that count until the user or the project says otherwise.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class SettingValuesAttribute(string id, string file) : RowAttribute(id)
{
    public string File { get; } = file;
}

/// <summary>A theme in a file beside the card.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class ThemeAttribute(string id, string file) : RowAttribute(id)
{
    public string File { get; } = file;
}

/// <summary>A set of keys in a file beside the card.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class KeySetAttribute(string id, string file) : RowAttribute(id)
{
    public string File { get; } = file;
}

/// <summary>An arrangement of panels in a file beside the card. One that every project is to begin with takes the place of the usual one:
/// <code>[Layout("mine", "mine.json"), Replaces("fluxion.build")]</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class LayoutAttribute(string id, string file) : RowAttribute(id)
{
    public string File { get; } = file;
    /// <summary>It is not among those a person chooses from, as one of a page before anything is open.</summary>
    public bool Unlisted { get; set; }
    /// <summary>The whole id of a command that is done when a person takes this arrangement, where it can be done then: to take up the tool
    /// it is for.</summary>
    public string? Then { get; set; }
}

/// <summary>On a method that gives a text: a part of the line at the window's foot. Null shows nothing.</summary>
public sealed class StatusAttribute(string id) : RowAttribute(id)
{
    public bool AtRight { get; set; }
    /// <summary>The method gives a <see cref="StatusWord"/>, which has a sign and a colour of its own.</summary>
    public bool Toned { get; set; }
    /// <summary>What a click on it does.</summary>
    public string? Command { get; set; }
}

/// <summary>On a method that takes a <see cref="Interface.PanelUi"/>: draws more than a command among the tools of the window's title, behind them; nothing
/// while it has nothing to show there.</summary>
public sealed class TitlePartAttribute(string id) : RowAttribute(id);

/// <summary>On a method that gives <see cref="StatusHints"/>: what the keys do while something goes on. Null while it does not.</summary>
public sealed class HintsAttribute(string id) : RowAttribute(id);

/// <summary>What a row says of itself, read from its card.</summary>
public static class RowValues
{
    /// <summary>Of a text with a space between each.</summary>
    internal static string[] Several(string? text) => text?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];

    extension(PluginRow row)
    {
        public string Id => row.Card.Id;
        public string? Icon => row.Text("icon");
        public int Order => (int)row.Number("order", 0);
        public string? Text(string name) => row.Card.Values.GetValueOrDefault(name);
        public bool Yes(string name) => row.Text(name) == "true";
        public double Number(string name, double otherwise) =>
            double.TryParse(row.Text(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : otherwise;
        public T Choice<T>(string name, T otherwise) where T : struct, Enum => Enum.TryParse<T>(row.Text(name), ignoreCase: true, out var choice) ? choice : otherwise;

        /// <summary>The name for people in the words' language. Where no file has one it is made of the id, so that a new
        /// row is never nameless.</summary>
        public string Title(Words words) => words.Find(row.Id + ".title") ?? FromId(row.Id);

        /// <summary>A sentence about it; null where there is none.</summary>
        public string? Tip(Words words) => words.Find(row.Id + ".tip");
    }

    extension(Words words)
    {
        /// <summary>A text, or null where no file has it.</summary>
        public string? Find(string id) => words[id] is var text && text != id ? text : null;
    }

    /// <summary><c>fluxion.tree.show-all</c> as "Show all".</summary>
    internal static string FromId(string id)
    {
        var last = id[(id.LastIndexOf('.') + 1)..].Replace('-', ' ');
        return last.Length == 0 ? id : char.ToUpperInvariant(last[0]) + last[1..];
    }
}

/// <summary>Finds the files that rows without code name, which lie in the folders of their plugins.</summary>
public sealed class RowFiles(Func<PluginOrder> order)
{
    public RowFiles(PluginHost host) : this(() => host.Order) { }

    /// <summary>What a row says of a file that goes with the one it is about, as the picture of a sky that is added to a scene.</summary>
    public const string With = "with";

    /// <summary>The whole path of the file a row names; null where it names none or its plugin is off.</summary>
    /// <param name="said">Where the row says it.</param>
    public string? PathOf(PluginRow row, string said = "file") =>
        row.Text(said) is { } file && order().Started.FirstOrDefault(card => card.Id == row.PluginId) is { } card ? Path.GetFullPath(Path.Combine(card.Folder, file)) : null;
}
