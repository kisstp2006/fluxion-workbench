// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;
using Fluxion.SceneText;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>What the project's files become in a scene, wherever they are dropped: in a view, in the tree or in the inspector. A row of
/// <see cref="DroppedAsAttribute"/> says it for a kind of file, and a file of code gives a thing the scripts and components that are
/// written in it.</summary>
public sealed class SceneDrops(IEditorContext editor)
{
    private const string Instance = "instance", Asset = "$asset";

    private PartLooks? _looks;
    private PartLooks Looks => _looks ??= new(editor, editor.Service<Workbench.Shell>().Words);

    /// <param name="look">The id of a view's look; null where it is no question of that, and the first row for the kind counts.</param>
    public PluginRow? RowFor(AssetEntry asset, string? look) => editor.Rows<DroppedAsAttribute>().FirstOrDefault(row => row.Text("asset") == asset.Kind
        && (look is null || row.Text("looks") is not { } looks || looks.Split(' ').Contains(look)) && FieldHints.HasEnding(asset.Path, row.Text("endings")));

    /// <summary>The scripts and components of the game that are written in a file of code.</summary>
    public IReadOnlyList<PartDescription> PartsIn(AssetEntry asset)
    {
        if (editor.FindService<ICode>() is not { Description: { } described } code || editor.FindService<IProject>() is not { IsOpen: true } project) return [];
        var file = Path.GetFullPath(Path.Combine(project.Folder, asset.Path));
        return [.. described.Parts.Where(part => part is { OfTheGame: true, CanCreate: true } && code.PlaceOf(part.Name) is { } place && Path.GetFullPath(place.File).Equals(file, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>Whether a file can be dropped on a scene.</summary>
    public bool Takes(AssetEntry asset, string? look) => RowFor(asset, look) is not null || PartsIn(asset).Count > 0;

    /// <summary>Whether a file goes onto a thing that is there, rather than becoming one of its own: a material, or a script.</summary>
    public bool IsGiven(AssetEntry asset, string? look) => RowFor(asset, look) is { } row ? row.Text("on") is not null : PartsIn(asset).Count > 0;

    /// <summary>Whether the file is the scene itself, which would stand in itself without an end.</summary>
    public static bool IsItself(ISceneDocument scene, AssetEntry asset) => scene.Path.Replace('\\', '/').EndsWith("/" + asset.Path, StringComparison.OrdinalIgnoreCase);

    /// <summary>What a file becomes: the components of a new thing, or null where it becomes none.</summary>
    public JsonObject? MadeOf(AssetEntry asset, string? look) =>
        RowFor(asset, look)?.Text("json") is { } json ? JsonNode.Parse(json.Replace(Asset, asset.Id.ToString()))!.AsObject() : null;

    /// <summary>Has what is about to be put into a scene read beside the window, which may be a large model, with a line and a stop where it takes
    /// a while.</summary>
    /// <param name="title">What that line says.</param>
    /// <returns>What was read, to be held until the things are there; null when they are not to be put there any more.</returns>
    public async Task<IDisposable?> ReadAhead(ISceneDocument scene, IEnumerable<JsonObject> made, string title)
    {
        // Without its place a thing is not drawn, and what it is drawn with would not be made ready.
        var list = new JsonArray([.. made.Select(WithNeeded)]);
        if (list.Count == 0) return Nothing.One;
        var reading = scene.ReadAheadAsync(SceneJson.Of(list));
        try { if (!reading.IsCompleted) await editor.Run(title, (_, stop) => reading.WaitAsync(stop)); }
        catch (OperationCanceledException)
        {
            LetGoOf(reading);
            return null;
        }
        if (!scene.IsGone) return await reading ?? Nothing.One;
        LetGoOf(reading);
        return null;
    }

    private static async void LetGoOf(Task<IDisposable?> reading) => (await reading)?.Dispose();

    /// <summary>What was read when nothing had to be.</summary>
    private sealed class Nothing : IDisposable
    {
        public static readonly Nothing One = new();
        public void Dispose() { }
    }

    /// <summary>Gives a thing what a file stands for, with whatever else that needs.</summary>
    /// <returns>False where the thing cannot have it, as a material without a mesh, and nothing was done.</returns>
    public bool Give(ISceneEdit edit, ISceneDocument scene, Guid thing, AssetEntry asset, string? look)
    {
        if (RowFor(asset, look) is not { } row)
        {
            var parts = PartsIn(asset);
            foreach (var part in parts) Add(edit, scene, thing, part.Name, part.IsScript);
            return parts.Count > 0;
        }
        if (row.Text("on") is { } needed && scene.ValueOf(thing, needed) is null || MadeOf(asset, look) is not { } given || given.ContainsKey(Instance)) return false;
        foreach (var (part, fields) in given)
        {
            if (scene.ValueOf(thing, part) is null) Add(edit, scene, thing, part, isScript: false, SceneJson.Of(fields));
            else foreach (var (field, value) in fields!.AsObject()) edit.Set(thing, $"{part}/{field}", SceneJson.Of(value));
        }
        return true;
    }

    /// <summary>The look by which it is decided what a file becomes in a scene that is not dropped into a view: that of its view, or the one it has
    /// most parts of.</summary>
    public string? LookFor(ISceneDocument scene, AssetEntry asset)
    {
        if (editor.FindService<IViews>()?.All.FirstOrDefault(view => view.Scene == scene)?.LookId is { } seen && RowFor(asset, seen) is not null) return seen;
        var parts = scene.File.Entities.SelectMany(entity => entity.Parts).ToLookup(part => part);
        return editor.Rows<ViewLookAttribute>().Where(row => RowFor(asset, row.Id) is not null).MaxBy(row => (row.Text("parts") ?? "").Split(' ').Sum(part => parts[part].Count()))?.Id;
    }

    /// <summary>Adds what a file becomes to a scene, where its place is that of what it hangs from.</summary>
    /// <param name="isOneOfMany">Whoever adds many gives them their free names together, which is much quicker.</param>
    /// <returns>Null where it becomes no thing, or was refused.</returns>
    public Guid? AddUnder(ISceneEdit edit, ISceneDocument scene, AssetEntry asset, string? look, Guid? parent, Guid? after, bool isOneOfMany = false)
    {
        if (MadeOf(asset, look) is not { } made) return null;
        WithNeeded(made).Insert(0, "name", asset.Name);
        if (edit.Add(SceneJson.Of(made), parent, after) is not [var added, ..]) return null;
        if (!isOneOfMany) edit.GiveFreeName(scene.File, added);
        return added;
    }

    /// <summary>Gives a new thing the components before the others without which they do nothing.</summary>
    private JsonObject WithNeeded(JsonObject made)
    {
        var needed = made.ContainsKey(Instance) ? [] : made.SelectMany(part => Looks.NeededBy(part.Key, made.ContainsKey)).Distinct().ToList();
        for (var index = 0; index < needed.Count; index++) made.Insert(index, needed[index], new JsonObject());
        return made;
    }

    /// <summary>Adds a component or a script to a thing, and before it those it does nothing without.</summary>
    /// <param name="json">Its fields; the standard ones where they are left out.</param>
    public void Add(ISceneEdit edit, ISceneDocument scene, Guid thing, string part, bool isScript, string? json = null)
    {
        if (isScript)
        {
            json ??= $"{{ \"{PartOf.ScriptType}\": {SceneJson.Text(part)} }}";
            var scripts = scene.PartsOf(thing).Where(each => each is { IsScript: true, IsTakenOff: false }).ToList();
            // What a scene says of an instance goes by the scripts' types, and what a thing of its own has is a list.
            if (scene.File.Find(thing) is not { Instance: null }) edit.Set(thing, PartOf.ByType(part, scripts.Count(each => each.Name == part)), json);
            else if (scripts.Count > 0) edit.Set(thing, $"{PartOf.Scripts}/{scripts.Count}", json);
            else edit.Set(thing, PartOf.Scripts, $"[{json}]");
            return;
        }
        if (scene.ValueOf(thing, part) is not null) return;
        foreach (var needed in Looks.NeededBy(part, has => scene.ValueOf(thing, has) is not null)) edit.Set(thing, needed, "{}");
        edit.Set(thing, part, json ?? "{}");
    }
}
