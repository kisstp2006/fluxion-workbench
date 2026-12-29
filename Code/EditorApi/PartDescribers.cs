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

    /// <summary>All of them were read by now. Until then one that is not known is no fault yet.</summary>
    bool IsReady => true;

    /// <summary>One of them is another, came or went, or all are read.</summary>
    event Action? Changed;
}

/// <summary>A script that can be added.</summary>
/// <param name="Value">What its key says.</param>
/// <param name="Icon">That of its type where it is left out.</param>
public readonly record struct PartChoice(string Value, string Title, string? Icon = null);

/// <summary>What the rows of <see cref="PartDescriberAttribute"/> know, once for the whole editor: <see cref="ICode.Described"/>. A script that is described goes by its value, where one in C# goes by
/// its class: with that name <see cref="ICode.Find"/> has its description, and <see cref="PartLooks"/> its title and icon.</summary>
public sealed class PartDescribers : IDisposable
{
    private const string Doing = "describing a script";

    /// <summary>One describer, with the type it is for and what it offered last.</summary>
    private sealed record Known(string Type, IPartDescriber By)
    {
        public Dictionary<string, PartChoice>? Choices { get; set; }
        public bool Is(string type, IPartDescriber by) => Type == type && By == by;
    }

    private readonly RowObjects<PartDescriberAttribute, IPartDescriber>? _made;
    private readonly Action? _leave;
    private IReadOnlyList<Known> _all = [];

    /// <summary>Those of all plugins, whichever are on.</summary>
    public PartDescribers(IEditorContext editor, Workbench.Shell shell)
    {
        _made = new(editor);
        void Look() => Take([.. editor.Rows<PartDescriberAttribute>().Select(row => (row.Text("part")!, By: _made.Of(row)!)).Where(static each => each.By is not null)]);
        shell.Plugins.Changed += Look;
        _leave = () => shell.Plugins.Changed -= Look;
        editor.WhenReady(Look);
    }

    /// <summary>Those that are given, for whoever has them at hand.</summary>
    public PartDescribers(params IReadOnlyList<(string Type, IPartDescriber By)> these) => Take(these);

    /// <summary>One of the scripts is another, came or went.</summary>
    public event Action? Changed;
    /// <summary>Counts these changes, for whoever keeps what it was told.</summary>
    public int Version { get; private set; }

    private void Take(IReadOnlyList<(string Type, IPartDescriber By)> now)
    {
        if (now.Count == _all.Count && now.Zip(_all).All(static pair => pair.Second.Is(pair.First.Type, pair.First.By))) return;
        foreach (var gone in _all) gone.By.Changed -= Tell;
        _all = [.. now.Select(static each => new Known(each.Type, each.By))];
        foreach (var each in _all) each.By.Changed += Tell;
        Tell();
    }

    private void Tell()
    {
        Version++;
        foreach (var each in _all) each.Choices = null;
        Changed.Tell();
    }

    private IEnumerable<Known> InUse => _all.Where(static each => !PluginCalls.IsLeftOut(each.By));

    /// <summary>The types whose scripts are described one by one, each with the key that says which one it is.</summary>
    public IEnumerable<(string Type, string Key)> Types => InUse.Select(static each => (each.Type, KeyOf(each.By)));

    /// <summary>All of all were read, so that one which is not known is not there.</summary>
    public bool IsReady => InUse.All(static each => PluginCalls.Ask(each.By, Doing, true, () => each.By.IsReady));

    /// <summary>What a script goes by: what its key says, where a describer of its type knows that, and else its type.</summary>
    /// <param name="jsonOf">What the script has at a key.</param>
    public string NameOf(string type, Func<string, string?> jsonOf)
    {
        foreach (var each in _all)
            if (each.Type == type && !PluginCalls.IsLeftOut(each.By) && SceneJson.Read(jsonOf(KeyOf(each.By))) is JsonValue json && json.TryGetValue<string>(out var value) && ChoiceOf(each, value) is not null) return value;
        return type;
    }

    /// <summary>The script of a name, and the type it is of; null for a class, and for one that is there no more.</summary>
    public (string Type, PartChoice Choice)? Knows(string name)
    {
        foreach (var each in InUse)
            if (ChoiceOf(each, name) is { } choice) return (each.Type, choice);
        return null;
    }

    public PartDescription? Find(string name) => DescriberOf(name) is { } by ? PluginCalls.Ask(by, Doing, null, () => by.Describe(name)) : null;

    /// <param name="member">A field, a message or a method of it, by its name in code; the script itself where it is left out.</param>
    public TextPlace? PlaceOf(string name, string? member = null) => DescriberOf(name) is { } by ? PluginCalls.Ask(by, Doing, null, () => by.PlaceOf(name, member)) : null;

    private IPartDescriber? DescriberOf(string name) => InUse.FirstOrDefault(each => ChoiceOf(each, name) is not null)?.By;

    /// <summary>All that can be added, each with the type it is of.</summary>
    public IEnumerable<(string Type, PartChoice Choice)> Choices => InUse.SelectMany(static each => ChoicesOf(each).Values.Select(choice => (each.Type, choice)));

    /// <summary>A new script of a name as a scene has it, <c>{ "type": …, "sheet": … }</c>: that of a class is its type alone.</summary>
    public string JsonOf(string name) => JsonOf(KeysOf(name));

    /// <summary>The same for one that was made this moment, which no describer may know yet.</summary>
    public string JsonOf(string type, string value) =>
        JsonOf(Types.FirstOrDefault(each => each.Type == type) is { Key: { } key } ? new JsonObject { [PartOf.ScriptType] = type, [key] = value } : new JsonObject { [PartOf.ScriptType] = type });

    private static string JsonOf(JsonObject keys) => "{ " + string.Join(", ", keys.Select(static key => $"{SceneJson.Text(key.Key)}: {SceneJson.Of(key.Value)}")) + " }";

    /// <summary>What says of a script which one it is: its type, and for one that is described its value too.</summary>
    public JsonObject KeysOf(string name)
    {
        foreach (var each in InUse)
            if (ChoiceOf(each, name) is not null) return new() { [PartOf.ScriptType] = each.Type, [KeyOf(each.By)] = name };
        return new() { [PartOf.ScriptType] = name };
    }

    private static string KeyOf(IPartDescriber by) => PluginCalls.Ask(by, Doing, "", () => by.Key);

    private static Dictionary<string, PartChoice> ChoicesOf(Known each)
    {
        if (each.Choices is { } kept) return kept;
        var choices = new Dictionary<string, PartChoice>();
        foreach (var choice in PluginCalls.Ask(each.By, Doing, [], () => each.By.All)) choices.TryAdd(choice.Value, choice);
        return each.Choices = choices;
    }

    /// <summary>One that is not offered may still be known, as one that a scene has and that cannot be read any more.</summary>
    private static PartChoice? ChoiceOf(Known each, string value) =>
        ChoicesOf(each).TryGetValue(value, out var choice) ? choice : PluginCalls.Ask(each.By, Doing, null, () => each.By.TitleOf(value)) is { } title ? new(value, title) : null;

    public void Dispose()
    {
        _leave?.Invoke();
        foreach (var each in _all) each.By.Changed -= Tell;
        _all = [];
        _made?.Dispose();
    }
}
