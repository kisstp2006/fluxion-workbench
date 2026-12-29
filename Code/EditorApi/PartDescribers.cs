// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;
using Fluxion.SceneText;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>On an <see cref="IPartDescriber"/>: scripts of one type are each what a file of theirs says, as what is made in another language than C#. With this row such a
/// script looks and behaves everywhere like a class of the game: in the inspector, among what can be added, in connections, in what is searched and in what is wrong.
/// <code>[PartDescriber("sheets", "Meadow.Plugins.SheetScript")]</code></summary>
/// <param name="part">The type of the scripts, as a scene names it.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PartDescriberAttribute(string id, string part) : RowAttribute(id)
{
    public string Part { get; } = part;
}

/// <summary>Knows what each script of one type is by one of its keys: <c>{ "type": "Meadow.Plugins.SheetScript", "sheet": "uid://5b0c…", "Speed": 2 }</c>. Its value there, the file's
/// id, is the script's name from then on, as the class is for one in C#. All of it is asked on the window's thread, and often: what was made is kept.</summary>
public interface IPartDescriber
{
    /// <summary>The key of the script that says which one it is: <c>sheet</c>.</summary>
    string Key { get; }

    /// <summary>All there are, to be offered where scripts are added.</summary>
    IReadOnlyList<PartChoice> All { get; }

    /// <summary>What one of them is, described like a class: its <see cref="PartDescription.Name"/> is the value, and the messages it sends are named with that before them,
    /// <c>uid://5b0c….Opened</c>. Null for a value it does not know.</summary>
    PartDescription? Describe(string value);

    /// <summary>What a person calls it: "Café door"; null for one it does not know.</summary>
    string? TitleOf(string value);

    /// <summary>Where it is written, or a field, a message or a method of it: what opens there is shown by <see cref="TextPlaces"/>.</summary>
    TextPlace? PlaceOf(string value, string? member = null);

    /// <summary>One of them is another, came or went.</summary>
    event Action? Changed;
}

/// <summary>A script that can be added.</summary>
/// <param name="Value">What its key says.</param>
/// <param name="Icon">That of its type where it is left out.</param>
public readonly record struct PartChoice(string Value, string Title, string? Icon = null);

/// <summary>What the rows of <see cref="PartDescriberAttribute"/> know. A script that is described so goes by its value, where one in C# goes by its class: with that name
/// <see cref="ICode.Find"/> has its description, and <see cref="PartLooks"/> its title and icon.</summary>
public sealed class PartDescribers(IEditorContext editor)
{
    private const string Doing = "describing a script";
    private readonly RowObjects<PartDescriberAttribute, IPartDescriber> _made = new(editor);

    /// <summary>All there are, each with the type it describes.</summary>
    public IEnumerable<(string Type, IPartDescriber By)> All =>
        editor.Rows<PartDescriberAttribute>().Select(row => (row.Text("part")!, By: _made.Of(row)!)).Where(static each => each.By is not null && !PluginCalls.IsLeftOut(each.By));

    /// <summary>What a script goes by: what its key says, where a describer of its type knows that, and else its type.</summary>
    /// <param name="jsonOf">What the script has at a key.</param>
    public string NameOf(string type, Func<string, string?> jsonOf)
    {
        foreach (var (described, by) in All)
            if (described == type && SceneJson.Read(jsonOf(KeyOf(by))) is JsonValue json && json.TryGetValue<string>(out var value) && TitleOf(by, value) is not null) return value;
        return type;
    }

    /// <summary>Who describes the script of a name, and its title; null for a class, and for one that is there no more.</summary>
    public (string Type, IPartDescriber By, string Title)? Knows(string name)
    {
        foreach (var (type, by) in All)
            if (TitleOf(by, name) is { } title) return (type, by, title);
        return null;
    }

    public PartDescription? Find(string name) => Knows(name) is { By: var by } ? PluginCalls.Ask(by, Doing, null, () => by.Describe(name)) : null;

    public TextPlace? PlaceOf(string name, string? member = null) => Knows(name) is { By: var by } ? PluginCalls.Ask(by, Doing, null, () => by.PlaceOf(name, member)) : null;

    /// <summary>All that can be added, each with the type it is of.</summary>
    public IEnumerable<(string Type, PartChoice Choice)> Choices => All.SelectMany(static each => PluginCalls.Ask(each.By, Doing, [], () => each.By.All).Select(choice => (each.Type, choice)));

    /// <summary>A new script of a name as a scene has it, <c>{ "type": …, "sheet": … }</c>: that of a class is its type alone.</summary>
    public string JsonOf(string name) => Knows(name) is var (type, by, _) ? $"{{ \"{PartOf.ScriptType}\": {SceneJson.Text(type)}, {SceneJson.Text(KeyOf(by))}: {SceneJson.Text(name)} }}" : $"{{ \"{PartOf.ScriptType}\": {SceneJson.Text(name)} }}";

    private static string KeyOf(IPartDescriber by) => PluginCalls.Ask(by, Doing, "", () => by.Key);
    private static string? TitleOf(IPartDescriber by, string value) => PluginCalls.Ask(by, Doing, null, () => by.TitleOf(value));
}
