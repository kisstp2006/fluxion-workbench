// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;
using Fluxion.Workbench;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>On any class of the plugin, or on a card: how a component or script is shown wherever it is met.
/// <code>[PartLook("SpotLight3D", Icon = "Lightbulb", Rank = 80, Common = "color intensity range angle")]</code>
/// Its name for people is the text "SpotLight3D.title" of the plugin, those of its fields are "SpotLight3D.angle", and
/// "field.angle" for a field that is called so in several.</summary>
/// <param name="id">The name a scene has for it.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class PartLookAttribute(string id) : RowAttribute(id)
{
    /// <summary>Of all that a thing is made of, the part with the greatest rank gives the thing its icon.</summary>
    public int Rank { get; set; }
    /// <summary>The keys of the fields that are seen at once, with a space between each and in this order; the rest stands under
    /// "More". All are seen at once where it is left out.</summary>
    public string? Common { get; set; }
    /// <summary>The key of the field that switches it on and off, shown in the head of its card.</summary>
    public string? Switch { get; set; }
    /// <summary>It is made by the engine from others, or of no use by itself, and is not offered to be added.</summary>
    public bool Unlisted { get; set; }
    /// <summary>It has no card in the inspector: what a scene keeps beside a component and only a tool can change, as the cells of
    /// a tile map.</summary>
    public bool Hidden { get; set; }
}

/// <summary>On any class of the plugin, or on a card: something that can be added to a scene.
/// <code>[Addable("box", """{ "PrimitiveMesh3D": {} }""", Icon = "Cube", Menu = "shapes", Looks = "3d", Needs = "Renderer3D")]</code></summary>
/// <param name="json">The components of the new thing, or a list of things as a scene has them, where the first is the one the
/// others hang from.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class AddableAttribute(string id, string json) : RowAttribute(id)
{
    public string Json { get; } = json;
    /// <summary>The id of the <see cref="MenuAttribute"/> it stands in; the menu "Add" itself where it is left out.</summary>
    public string? Menu { get; set; }
    /// <summary>Which place it has: <c>2d</c>, <c>3d</c> or <c>screen</c>; none where it is left out.</summary>
    public string? Look { get; set; }
    /// <summary>The engine's plugin without which it is not offered.</summary>
    public string? Needs { get; set; }
    /// <summary>How high above what it is put on its place is, in metres: half the height of what stands there.</summary>
    public double Lift { get; set; }
}

/// <summary>On any class of the plugin, or on a card: what a new scene begins with.
/// <code>[SceneStart("space", """[{ "name": "Camera", "Transform3D": {}, "Camera3D": {} }]""", Icon = "Cube", Needs = "Renderer3D")]</code>
/// A name in it is that of a word of the plugin where there is one, <c>space.Camera</c>. The first by its order that a project can
/// have is what "New scene" makes.</summary>
/// <param name="json">The list of its things, as a scene has them.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class SceneStartAttribute(string id, string json) : RowAttribute(id)
{
    public string Json { get; } = json;
    /// <summary>The engine's plugin without which it is not offered.</summary>
    public string? Needs { get; set; }
}

/// <summary>Things of a scene that are dragged, as from the tree onto a field.</summary>
public sealed record DraggedThings(ISceneDocument Scene, IReadOnlyList<Guid> Entities);

/// <summary>How a part is shown.</summary>
public sealed record PartLook(string Part, string Title, string Icon, int Order, int Rank, IReadOnlyList<string>? Common, string? Switch, bool IsListed, bool HasCard = true);

/// <summary>Finds how parts are shown, by the rows of <see cref="PartLookAttribute"/>, and from their names in code where there is
/// none.</summary>
public sealed class PartLooks
{
    private const string ScriptIcon = "Code", OtherIcon = "ComponentAdd";

    private readonly Dictionary<string, PluginRow> _rows = [];
    private readonly Dictionary<string, PartLook> _made = [];
    private readonly Words _words;

    public PartLooks(IEditorContext editor, Words words)
    {
        _words = words;
        foreach (var row in editor.Rows<PartLookAttribute>()) _rows.TryAdd(PartOf(row), row);
    }

    /// <summary>The part a row is of: its id without the plugin's.</summary>
    public static string PartOf(PluginRow row) => row.Id[(row.PluginId.Length + 1)..];

    /// <summary>The least rank with which a part says what a thing is, rather than something about it.</summary>
    private const int TellingRank = 40;

    /// <summary>The icon that stands in a view for a thing with nothing to be seen, as a lamp or a camera; null where no part of it
    /// says what it is.</summary>
    public string? MarkOf(SceneText.SceneEntity thing) => thing.Parts.Where(Knows).Select(part => Of(part)).Where(look => look.Rank >= TellingRank).MaxBy(look => look.Rank)?.Icon;

    /// <summary>The icon of a thing: of the part that says most of what it is.</summary>
    /// <param name="thing">Null for what is inside an instance.</param>
    public string IconOf(SceneText.SceneEntity? thing) => thing is null or { Instance: not null } ? Icons.Cube
        : thing.Parts.Where(Knows).Select(part => Of(part)).Where(look => look.Rank > 0).MaxBy(look => look.Rank) is { } most ? IconNames.Letter(most.Icon) : Icons.Midpoint;

    /// <summary>Whether a row tells of it: it is then one that the engine or a plugin knows, rather than the game's own.</summary>
    public bool Knows(string part) => _rows.ContainsKey(part);

    public PartLook Of(string part, bool isScript = false)
    {
        if (_made.TryGetValue(part, out var look)) return look;
        var row = _rows.GetValueOrDefault(part);
        var title = (row is null ? null : _words.Find(row.Id + ".title")) ?? FromName(part);
        return _made[part] = new(part, title, row?.Icon ?? (isScript ? ScriptIcon : OtherIcon), row?.Order ?? 0, (int)(row?.Number("rank", 0) ?? 0),
            row?.Text("common")?.Split(' ', StringSplitOptions.RemoveEmptyEntries), row?.Text("switch"), row?.Yes("unlisted") != true, row?.Yes("hidden") != true);
    }

    /// <summary>"RayCast3D" is "Ray cast 3D".</summary>
    private static string FromName(string part)
    {
        var name = part[(part.LastIndexOf('.') + 1)..];
        foreach (var end in (string[])["2D", "3D"])
            if (name.Length > end.Length && name.EndsWith(end, StringComparison.Ordinal)) return FieldRow.TitleOf(name[..^end.Length]) + " " + end;
        return FieldRow.TitleOf(name);
    }

    /// <summary>A field's name for people.</summary>
    public string TitleOf(string part, FieldRow field) => _rows.GetValueOrDefault(part) is { } row
        && (_words.Find($"{row.Id}.{field.Field.Key}") ?? _words.Find($"{row.PluginId}.field.{field.Field.Key}")) is { } title ? title : field.Title;

    /// <summary>The name of one value of a choice.</summary>
    public string TitleOf(string part, ChoiceDescription choice) => (_rows.GetValueOrDefault(part) is { } row ? _words.Find($"{row.PluginId}.choice.{choice.Name}") : null) ?? FieldRow.TitleOf(choice.Name);
}

/// <summary>Follows the scene that is worked on, whichever it is, for panels that show something of it.</summary>
public sealed class SceneWatch : IDisposable
{
    private readonly IDocuments _documents;
    private readonly Action<SceneChange?> _changed;
    private readonly Action _picked;

    /// <param name="changed">The scene changed; with null it is another one, or none. The one there is at first is not told of.</param>
    /// <param name="picked">Something else is picked in it.</param>
    public SceneWatch(IDocuments documents, Action<SceneChange?> changed, Action picked)
    {
        (_documents, _changed, _picked) = (documents, changed, picked);
        documents.ActiveChanged += Follow;
        documents.Changed += Follow;
        documents.SelectionChanged += picked;
        Scene = documents.ActiveScene;
        if (Scene is not null) Scene.SceneChanged += changed;
    }

    /// <summary>The scene worked on last: it stays while another kind of document is in front, until it is closed.</summary>
    public ISceneDocument? Scene { get; private set; }

    public void Dispose()
    {
        _documents.ActiveChanged -= Follow;
        _documents.Changed -= Follow;
        _documents.SelectionChanged -= _picked;
        if (Scene is not null) Scene.SceneChanged -= _changed;
        Scene = null;
    }

    private void Follow()
    {
        var scene = _documents.ActiveScene ?? (Scene is not null && _documents.Open.Contains(Scene) ? Scene : null);
        if (scene == Scene) return;
        if (Scene is not null) Scene.SceneChanged -= _changed;
        Scene = scene;
        if (scene is not null) scene.SceneChanged += _changed;
        _changed(null);
    }
}
