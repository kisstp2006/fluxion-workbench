// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scenes;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;
using Fluxion.SceneText;
using Fluxion.Workbench;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>On any class of the plugin, or on a card: how a component or script is shown wherever it is met.
/// <code>[PartLook("SpotLight3D", Icon = "Lightbulb", Rank = 80, Common = "color intensity range angle")]</code>
/// Its name for people is the text "SpotLight3D.title" of the plugin, those of its fields are "SpotLight3D.angle", and
/// "field.angle" for a field that is called so in several; those of the values of a choice are "SpotLight3D.choice.soft" and "choice.soft".</summary>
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
    /// <summary>The id of what it stands among where parts are offered to be added: of a <see cref="PartSectionAttribute"/>, or of a menu of such things.
    /// One with a dot in it is the whole id of another plugin's, as <c>fluxion.parts.lamps</c>.</summary>
    public string? Section { get; set; }
    /// <summary>The parts it does nothing without, with a space between each: they are added with it where a thing lacks them. Of several
    /// that would do, as a place in 2D or on a screen, <c>|</c> stands between them, and the first comes where there is none.</summary>
    public string? Needs { get; set; }
    /// <summary>A part that stands as one row in the card of this one, with a tick that adds it or switches it, as the shadows of a lamp.
    /// The rest of its fields are among those under "More".</summary>
    public string? Joined { get; set; }
    /// <summary>What its icon goes by: a field, and an icon for each value that has its own, as
    /// <c>shape Sphere=Circle Cylinder=Database</c>.</summary>
    public string? Icons { get; set; }
    /// <summary>It has no card in the inspector: what a scene keeps beside a component and only a tool can change, as the cells of
    /// a tile map.</summary>
    public bool Hidden { get; set; }
}

/// <summary>On any class of the plugin, or on a card: a heading of the parts that can be added to a thing, as "Sound" (<see cref="PartLookAttribute.Section"/>).</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class PartSectionAttribute(string id) : RowAttribute(id);

/// <summary>On any class of the plugin, or on a card: something that can be added to a scene.
/// <code>[Addable("box", """{ "PrimitiveMesh3D": {} }""", Icon = "Cube", Menu = "shapes", Look = "3d", Needs = "Renderer3D")]</code></summary>
/// <param name="json">The components of the new thing, or a list of things as a scene has them, where the first is the one the
/// others hang from.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class AddableAttribute(string id, string json) : RowAttribute(id)
{
    public string Json { get; } = json;
    /// <summary>The id of the <see cref="MenuAttribute"/> it stands in, whole for one of another plugin; the menu "Add" itself where it is left out.</summary>
    public string? Menu { get; set; }
    /// <summary>A file of the plugin that it needs, as the picture of a sky: its path beside the card. The project gets a copy of it, unless it has one, whose UUID
    /// stands where <see cref="Json"/> has <c>$asset</c>.</summary>
    public string? With { get; set; }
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
    /// <summary>Behind a row's whole id, the command that puts its things into the open scene, for one that has nothing yet.</summary>
    public const string Begin = ".begin";
    public string Json { get; } = json;
    /// <summary>The engine's plugin without which it is not offered.</summary>
    public string? Needs { get; set; }
}

/// <summary>Things of a scene that are dragged, as from the tree onto a field.</summary>
public sealed record DraggedThings(ISceneDocument Scene, IReadOnlyList<Guid> Entities);

/// <summary>How a part is shown.</summary>
public sealed record PartLook(string Part, string Title, string Icon, int Order, int Rank, IReadOnlyList<string>? Common, string? Switch, bool IsListed, bool HasCard = true)
{
    /// <summary>What it stands among where it is offered (<see cref="PartLookAttribute.Section"/>), and where that stands among the others; null where it is not said.</summary>
    public (string Title, int Order)? Section { get; init; }
    /// <summary>What it does nothing without: of each, one of the parts that would do.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Needs { get; init; } = [];
    /// <summary>The part that stands in its card; null for none.</summary>
    public string? Joined { get; init; }
    /// <summary>The field its icon goes by, and the icons of the values that have their own.</summary>
    public (string Field, IReadOnlyDictionary<string, string> Icons)? IconBy { get; init; }

    /// <summary>Makes one field of numbers that the code keeps apart and that belong together to a person, as a place of its x and y: those that stand in <see cref="Common"/> with a comma between them.</summary>
    public void Join(List<FieldDescription> fields)
    {
        foreach (var keys in (Common ?? []).Where(static wanted => wanted.Contains(',')).Select(static wanted => wanted.Split(',')))
        {
            var parts = keys.Select(key => fields.Find(field => field.Key == key && field.Shape is FieldShape.Number or FieldShape.Whole)).OfType<FieldDescription>().ToArray();
            if (parts.Length != keys.Length) continue;
            var hints = parts[0].Hints.ToDictionary();
            if (parts[0].Shape == FieldShape.Whole) hints.TryAdd("range.step", "1");
            var standard = "{ " + string.Join(", ", parts.Select(part => $"\"{part.Key}\": {part.Default ?? "0"}")) + " }";
            fields[fields.IndexOf(parts[0])] = parts[0] with { Key = string.Join(", ", keys), Shape = FieldShape.Vector, Of = null, Default = standard, Hints = hints };
            fields.RemoveAll(parts.Contains);
        }
    }
}

/// <summary>On any class of the plugin, or on a card: the icon of the things in a group, whatever they are else, as of the player.</summary>
/// <param name="group">The group's name.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class GroupLookAttribute(string group) : RowAttribute(group);

/// <summary>What a scene keeps of a thing for whoever works on it, and the game takes no notice of.</summary>
public static class SceneTools
{
    /// <summary>A click in a view passes over the thing and what hangs from it.</summary>
    public const string Locked = "locked";
    /// <summary>The icon it has instead of that of its parts, by its name.</summary>
    public const string Icon = "icon";

    /// <summary>What has a part of a scene come and go. Only the scene that has an instance says it of the instance, and never its file.</summary>
    public const string Layer = "SceneLayer";

    /// <summary>Whether a thing is locked itself.</summary>
    public static bool IsLocked(this ISceneDocument scene, Guid thing) => scene.ValueOf(thing, Locked) == "true";

    /// <summary>Whether a thing or one that it hangs from is locked.</summary>
    public static bool IsHeldFast(this ISceneDocument scene, Guid thing)
    {
        for (Guid? each = thing; each is { } now; each = scene.Above(now))
            if (scene.IsLocked(now)) return true;
        return false;
    }

    /// <summary>What a thing hangs from, in the scene or inside an instance; null where that is the scene.</summary>
    public static Guid? Above(this ISceneDocument scene, Guid thing)
    {
        if (scene.File.Find(thing) is { } own) return own.Parent;
        return scene.InWorld(thing) is { IsAlive: true, Parent: { IsAlive: true } above } ? above.Uuid.ToGuid() : null;
    }

    /// <summary>Locks things or lets them go. What a thing is anyway is not written.</summary>
    public static void Lock(this ISceneEdit edit, ISceneDocument scene, Guid thing, bool isLocked)
    {
        if (scene.IsLocked(thing) == isLocked) return;
        if (scene.Json(thing, Locked) is not null) edit.PutBack(thing, Locked);
        if (scene.IsLocked(thing) != isLocked) edit.Set(thing, Locked, isLocked ? "true" : "false");
    }
}

/// <summary>Finds how parts are shown, by the rows of <see cref="PartLookAttribute"/>, and from their names in code where there is
/// none.</summary>
public sealed class PartLooks
{
    private const string ScriptIcon = "Code", OtherIcon = "ComponentAdd";

    private readonly Dictionary<string, PluginRow> _rows = [];
    private readonly Dictionary<string, PartLook> _made = [];
    /// <summary>The icons of groups, by a group's name as it is written.</summary>
    private readonly Dictionary<string, string> _ofGroups = [];
    private readonly IEditorContext _editor;
    private readonly Words _words;

    public PartLooks(IEditorContext editor, Words words)
    {
        (_editor, _words, _places) = (editor, words, [.. PlaceParts.NamesIn(editor)]);
        foreach (var row in editor.Rows<PartLookAttribute>()) _rows.TryAdd(PartOf(row), row);
        foreach (var row in editor.Rows<GroupLookAttribute>()) _ofGroups.TryAdd($"\"{PartOf(row)}\"", IconNames.Letter(row.Icon ?? OtherIcon));
    }

    /// <summary>The part a row is of: its id without the plugin's.</summary>
    public static string PartOf(PluginRow row) => row.Id[(row.PluginId.Length + 1)..];

    /// <summary>The least rank with which a part says what a thing is, rather than something about it.</summary>
    private const int TellingRank = 40;

    /// <summary>The icon that stands in a view for a thing with nothing to be seen, as a lamp or a camera; null where no part of it
    /// says what it is.</summary>
    public string? MarkOf(SceneText.SceneEntity thing) => thing.Parts.Where(Knows).Select(part => Of(part)).Where(look => look.Rank >= TellingRank).MaxBy(look => look.Rank)?.Icon;

    /// <summary>What a value of a thing is called, with its part before it: "Point light: Range".</summary>
    /// <param name="path">As <see cref="PartOf.Path"/> with the field behind it, or of a part alone.</param>
    public string TitleOf(string path) => TitleAt(path, null);

    /// <summary>The same where a script goes by another thing than its type (<see cref="ICode.NameOf"/>).</summary>
    /// <param name="name">What it goes by; null for its type.</param>
    public string TitleAt(string path, string? name)
    {
        var script = Api.PartOf.ScriptIn(path);
        var steps = ScenePath.Steps(path);
        var part = script is { } one ? Of(name ?? one.Type, true).Title : Knows(steps[0]) ? Of(steps[0]).Title : FieldRow.TitleOf(steps[0]);
        var field = script is { } its ? its.Field : steps.Length > 1 ? ScenePath.Of(steps[^1]) : "";
        return field.Length == 0 ? part : $"{part}: {TitleOf(script is null ? steps[0] : name ?? script.Value.Type, ScenePath.Steps(field)[^1])}";
    }

    /// <summary>The icon of a thing of a scene, or of one inside an instance, wherever it is shown: its own where it has one, a cube for an
    /// instance, that of the part that says most of what it is, and a folder for one that is there only to hold others.</summary>
    public string IconOf(ISceneDocument scene, Guid thing)
    {
        var there = scene.InWorld(thing);
        var isInstance = scene.File.Find(thing) is { } own ? own.Instance is not null : scene.World.TryGetModule<SceneKept>(out var kept) && kept.InstanceOf(there.Id) is not null;
        var icon = IconOf(scene.TextOf(thing), isInstance, otherwise: "");
        if (icon.Length > 0) return icon;
        // The world may have yet to come, and what is inside instances is only there.
        return there.IsAlive ? there.Children.Count > 0 ? Icons.FolderClosed : Icons.Midpoint : scene.File.Entities.Any(each => each.Parent == thing) ? Icons.FolderClosed : Icons.Midpoint;
    }

    /// <param name="text">All that it has; null for one that is not there.</param>
    /// <param name="isInstance">It is one of the scene's own instances.</param>
    /// <param name="otherwise">What stands for a thing with nothing that tells what it is, as a folder for one that others hang from.</param>
    public string IconOf(SceneText.SceneEntity? text, bool isInstance, string otherwise = Icons.Midpoint)
    {
        if (text?.Json(SceneTools.Icon) is { Length: > 2 } own) return IconNames.Letter(own.Trim('"'));
        if (text?.Json(SceneGroups.Groups) is { } groups)
            foreach (var (group, icon) in _ofGroups)
                if (groups.Contains(group, StringComparison.Ordinal)) return icon;
        if (isInstance || text is null) return Icons.Cube;
        return MostTelling(text.Parts) is { } most ? IconNames.Letter(IconBy(most, text)) : otherwise;
    }

    /// <summary>The same for a thing of which no more is known than what it is made of.</summary>
    public string IconOf(IEnumerable<string> parts, bool isInstance, string otherwise = Icons.Midpoint) => isInstance ? Icons.Cube : MostTelling(parts) is { } most ? IconNames.Letter(most.Icon) : otherwise;

    private PartLook? MostTelling(IEnumerable<string> parts)
    {
        PartLook? most = null;
        foreach (var part in parts)
            if (Knows(part) && Of(part) is { Rank: > 0 } look && look.Rank > (most?.Rank ?? 0)) most = look;
        return most;
    }

    /// <summary>The icon of a part of a thing, which may go by one of its fields, as that of a shape.</summary>
    private static string IconBy(PartLook look, SceneText.SceneEntity text) =>
        look.IconBy is { } by && text.Json($"{look.Part}/{by.Field}")?.Trim('"') is { } value && by.Icons.TryGetValue(value.Replace("_", ""), out var icon) ? icon : look.Icon;

    /// <summary>Whether a part says where a thing is (<see cref="PlacePartAttribute"/>).</summary>
    public bool IsPlace(string part) => _places.Contains(part);
    private readonly HashSet<string> _places;

    /// <summary>Whether a row tells of it: it is then one that the engine or a plugin knows, rather than the game's own.</summary>
    public bool Knows(string part) => _rows.ContainsKey(part);

    /// <summary>The parts whose names for people have some words in them.</summary>
    public IReadOnlyList<string> Called(string words) => [.. _rows.Keys.Where(part => Of(part).Title.Contains(words, StringComparison.CurrentCultureIgnoreCase))];

    /// <param name="part">Its name, or what a script goes by that a plugin describes (<see cref="ICode.NameOf"/>).</param>
    public PartLook Of(string part, bool isScript = false)
    {
        var row = _rows.GetValueOrDefault(part);
        // It may be called otherwise the next time.
        if (row is null && _editor.FindService<ICode>()?.Described?.Knows(part) is var (type, choice))
            return new(part, choice.Title, choice.Icon ?? Of(type, isScript: true).Icon, 0, 0, null, null, IsListed: true);
        if (_made.TryGetValue(part, out var look)) return look;
        var title = (row is null ? null : _words.Find(row.Id + ".title")) ?? FromName(part);
        return _made[part] = new(part, title, row?.Icon ?? (isScript ? ScriptIcon : OtherIcon), row?.Order ?? 0, (int)(row?.Number("rank", 0) ?? 0),
            row?.Text("common")?.Split(' ', StringSplitOptions.RemoveEmptyEntries), row?.Text("switch"), row?.Yes("unlisted") != true, row?.Yes("hidden") != true)
        {
            Needs = [.. (row?.Text("needs") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(need => need.Split('|'))],
            Joined = row?.Text("joined"), IconBy = IconsIn(row?.Text("icons")),
            Section = SectionOf(row),
        };
    }

    /// <summary>A part with its fields as a person sees them, by <see cref="PartLook.Join"/>.</summary>
    public PartDescription AsSeen(PartDescription part) => _seen.GetValue(part, part =>
    {
        List<FieldDescription> fields = [.. part.Fields];
        Of(part.Name, part.IsScript).Join(fields);
        return fields.Count == part.Fields.Count ? part : part with { Fields = fields };
    });
    private readonly ConditionalWeakTable<PartDescription, PartDescription> _seen = [];

    private (string, int)? SectionOf(PluginRow? row) =>
        row?.Text("section") is { } id && _editor.FindRow(CommandTable.Whole(row, id)) is { } section ? (section.Title(_words), section.Order) : null;

    /// <summary>"shape Sphere=Circle" as the field and the icons of its values.</summary>
    private static (string, IReadOnlyDictionary<string, string>)? IconsIn(string? told) => told?.Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [var field, .. var pairs] ? null
        : (field, pairs.Select(pair => pair.Split('=')).Where(pair => pair.Length == 2).ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase));

    /// <summary>The parts that are to come with one that is added: those of what it needs that a thing has none of, and what these need.</summary>
    /// <param name="has">Whether the thing has a part.</param>
    public IReadOnlyList<string> NeededBy(string part, Func<string, bool> has)
    {
        var needed = new List<string>();
        var asked = new Stack<string>([part]);
        while (asked.TryPop(out var next))
            foreach (var ways in Of(next).Needs)
                if (!ways.Any(way => has(way) || way == part || needed.Contains(way)))
                {
                    needed.Add(ways[0]);
                    asked.Push(ways[0]);
                }
        return needed;
    }

    /// <summary>The part that says where a thing is without which one does nothing, as a place in 3D for a lamp; null where it is of use anywhere.</summary>
    public string? PlaceOf(string part) => IsPlace(part) ? part : NeededBy(part, _ => false).FirstOrDefault(IsPlace);

    /// <summary>"RayCast3D" is "Ray cast 3D".</summary>
    private static string FromName(string part)
    {
        var name = part[(part.LastIndexOf('.') + 1)..];
        foreach (var end in (string[])["2D", "3D"])
            if (name.Length > end.Length && name.EndsWith(end, StringComparison.Ordinal)) return FieldRow.TitleOf(name[..^end.Length]) + " " + end;
        return FieldRow.TitleOf(name);
    }

    /// <summary>A field's name for people.</summary>
    public string TitleOf(string part, FieldRow field) => TitleOf(part, field.Field);
    public string TitleOf(string part, FieldDescription field) => _rows.GetValueOrDefault(part) is { } row
        && (_words.Find($"{row.Id}.{field.Key}") ?? _words.Find($"{row.PluginId}.field.{field.Key}")) is { } title ? title : FieldRow.TitleOf(field);

    /// <summary>What a part is for, in a sentence or two: the text <c>Sprite.about</c> of the plugin that shows it. Null where it has none.</summary>
    public string? AboutOf(string part) => _rows.GetValueOrDefault(part) is { } row ? _words.Find($"{row.Id}.about") : null;

    /// <summary>What the texts of a part begin with; null where no plugin shows it.</summary>
    public string? IdOf(string part) => _rows.GetValueOrDefault(part)?.Id;

    /// <summary>What a field is for, in the language of the editor where a plugin has a text, or as its code says.</summary>
    public string? TipOf(FieldRow row) => HelpOf(row.Holder, row.Field);

    /// <summary>The same for a field by its place: the text of the plugin that shows the part, <c>RigidBody3D.linear_damp.help</c>. Numbers that
    /// stand in one line have theirs below each other.</summary>
    /// <param name="holder">The part, and the way to the field in it: "Material3D", "material3d/toon".</param>
    public string? HelpOf(string holder, FieldDescription field)
    {
        var steps = holder.Split('/');
        if (_rows.GetValueOrDefault(steps[0]) is not { } look) return field.Doc;
        // The place of an item in its list is no part of a text's name.
        var place = string.Join('.', steps.Skip(1).Where(static step => !int.TryParse(step, out _)).Prepend(look.Id));
        var help = string.Join('\n', field.Key.Split(FieldRow.BetweenKeys).Select(key => _words.Find($"{place}.{key}.help")).OfType<string>().Distinct());
        return help.Length > 0 ? help : field.Doc;
    }

    /// <summary>What a group of fields is called (<see cref="FieldRow.Category"/>).</summary>
    public string GroupTitleOf(string part, string category) =>
        (_rows.GetValueOrDefault(part) is { } row ? _words.Find($"{row.PluginId}.group.{category.ToLowerInvariant().Replace(' ', '-')}") : null) ?? category;

    /// <summary>The same for a field by its key, where there is no row of it.</summary>
    public string TitleOf(string part, string key) => (_rows.GetValueOrDefault(part) is { } row ? _words.Find($"{row.Id}.{key}") ?? _words.Find($"{row.PluginId}.field.{key}") : null)
        // The code may have a title for it.
        ?? (_editor.FindService<ICode>()?.Find(part)?.FieldAt([key]) is { } known ? FieldRow.TitleOf(known) : FieldRow.TitleOf(key));

    /// <summary>The name of one value of a choice.</summary>
    public string TitleOf(string part, ChoiceDescription choice) => (_rows.GetValueOrDefault(part) is { } row ? _words.Find($"{row.Id}.choice.{choice.Name}") ?? _words.Find($"{row.PluginId}.choice.{choice.Name}") : null) ?? FieldRow.TitleOf(choice.Name);
}

/// <summary>Follows the scene that is worked on, whichever it is, for panels that show something of it.</summary>
public sealed class SceneWatch : IDisposable
{
    private readonly IDocuments _documents;
    private readonly Action<SceneChange?> _changed;
    private readonly Action _picked;
    private readonly Action? _posed;

    /// <param name="changed">The scene changed; with null it is another one, or none. The one there is at first is not told of.</param>
    /// <param name="picked">Something else is picked in it.</param>
    /// <param name="posed">It is seen otherwise with its text as it was (<see cref="ISceneDocument.Posed"/>), which may be so in every frame: for whom that is something.</param>
    public SceneWatch(IDocuments documents, Action<SceneChange?> changed, Action picked, Action? posed = null)
    {
        (_documents, _changed, _picked, _posed) = (documents, changed, picked, posed);
        documents.ActiveChanged += Follow;
        documents.Changed += Follow;
        documents.SelectionChanged += picked;
        Scene = documents.LastScene;
        if (Scene is not null) Listen(Scene);
    }

    /// <summary>That of <see cref="IDocuments.LastScene"/>.</summary>
    public ISceneDocument? Scene { get; private set; }

    public void Dispose()
    {
        _documents.ActiveChanged -= Follow;
        _documents.Changed -= Follow;
        _documents.SelectionChanged -= _picked;
        if (Scene is not null) Leave(Scene);
        Scene = null;
    }

    private void Listen(ISceneDocument scene)
    {
        scene.SceneChanged += _changed;
        scene.Posed += _posed;
    }

    private void Leave(ISceneDocument scene)
    {
        scene.SceneChanged -= _changed;
        scene.Posed -= _posed;
    }

    private void Follow()
    {
        var scene = _documents.LastScene;
        if (scene == Scene) return;
        if (Scene is not null) Leave(Scene);
        Scene = scene;
        if (scene is not null) Listen(scene);
        _changed(null);
    }
}

/// <summary>The things of a scene that a view asks for with every picture it draws, as those that have a mark: all are looked at once, and after
/// that only what became another. So a scene of ten thousand things costs no more to draw than one of ten.
/// <code>
/// private readonly KeptThings&lt;string&gt; _marked = new(thing => looks.MarkOf(thing));
/// foreach (var (thing, icon) in _marked.In(view.Scene)) …
/// </code></summary>
/// <param name="of">What is kept of a thing, told by its text alone; null for one that is not of these.</param>
public sealed class KeptThings<TKept>(Func<SceneText.SceneEntity, TKept?> of) : IDisposable where TKept : class
{
    private readonly ConditionalWeakTable<ISceneDocument, Kept> _scenes = [];

    public IReadOnlyDictionary<Guid, TKept> In(ISceneDocument scene) => _scenes.GetValue(scene, scene => new(scene, of)).Now();

    /// <summary>Leaves a thing out until its text is another, as one that turned out to have a shape of its own. It may be done while they are gone
    /// through.</summary>
    public void Leave(ISceneDocument scene, Guid thing)
    {
        if (_scenes.TryGetValue(scene, out var kept)) kept.Leave(thing);
    }

    public void Dispose()
    {
        foreach (var (_, kept) in _scenes) kept.Dispose();
        _scenes.Clear();
    }

    /// <summary>Those of one scene.</summary>
    private sealed class Kept : IDisposable
    {
        private readonly ISceneDocument _scene;
        private readonly Func<SceneText.SceneEntity, TKept?> _of;
        private readonly Dictionary<Guid, TKept> _things = [];
        private bool _isOld = true;

        public Kept(ISceneDocument scene, Func<SceneText.SceneEntity, TKept?> of)
        {
            (_scene, _of) = (scene, of);
            scene.SceneChanged += Changed;
        }

        public Dictionary<Guid, TKept> Now()
        {
            if (!_isOld) return _things;
            _isOld = false;
            _things.Clear();
            foreach (var text in _scene.File.Entities) Look(text);
            return _things;
        }

        public void Leave(Guid thing) => _things.Remove(thing);

        /// <summary>What came, went or changed is told of by name, unless the whole was read again.</summary>
        private void Changed(SceneChange change)
        {
            _isOld |= change.LoadedAgain;
            if (_isOld) return;
            foreach (var thing in change.Entities)
            {
                _things.Remove(thing);
                if (_scene.File.Find(thing) is { } text) Look(text);
            }
        }

        private void Look(SceneText.SceneEntity text)
        {
            if (_of(text) is { } kept) _things[text.Key] = kept;
        }

        public void Dispose() => _scene.SceneChanged -= Changed;
    }
}
