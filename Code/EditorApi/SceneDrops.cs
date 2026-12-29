// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;
using Fluxion.SceneText;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>What the project's files become in a scene, wherever they are dropped: in a view, in the tree or in the inspector. A row of
/// <see cref="DroppedAsAttribute"/> says it for a kind of file, and a file of code gives a thing the scripts and components that are
/// written in it, or the one script that a plugin says it is (<see cref="IPartDescriber"/>).</summary>
public sealed class SceneDrops(IEditorContext editor)
{
    private PartDescribers? Described => editor.FindService<ICode>()?.Described;
    private const string Instance = "instance", Asset = "$asset", Surface = "$surface", Scene = "scene";

    private PartLooks? _looks;
    private PartLooks Looks => _looks ??= new(editor, editor.Service<Workbench.Shell>().Words);

    /// <param name="look">The id of a view's look; null where it is no question of that, and the first row for the kind counts.</param>
    public PluginRow? RowFor(AssetEntry asset, string? look) => RowsFor(asset, look).FirstOrDefault();

    private IEnumerable<PluginRow> RowsFor(AssetEntry asset, string? look, bool onSurface = false) => editor.Rows<DroppedAsAttribute>().Where(row => row.Text("asset") == asset.Kind
        && row.Yes("onSurface") == onSurface && (look is null || row.Text("looks") is not { } looks || looks.Split(' ').Contains(look)) && FieldHints.HasEnding(asset.Path, row.Text("endings")));

    /// <summary>The scripts and components of the game that are written in a file of code, or the script that the file is.</summary>
    public IReadOnlyList<PartDescription> PartsIn(AssetEntry asset)
    {
        if (Described?.Find(asset.Id.ToString()) is { } whole) return [whole];
        if (editor.FindService<ICode>() is not { Description: { } described } code || editor.FindService<IProject>() is not { IsOpen: true } project) return [];
        var file = Path.GetFullPath(Path.Combine(project.Folder, asset.Path));
        return [.. described.Parts.Where(part => part is { OfTheGame: true, CanCreate: true } && code.PlaceOf(part.Name) is { } place && Path.GetFullPath(place.File).Equals(file, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>Whether a file can be dropped on a scene.</summary>
    public bool Takes(AssetEntry asset, string? look) => RowFor(asset, look) is not null || PartsIn(asset).Count > 0;

    /// <summary>Whether a thing can be given a file by a row, as a material by what has a shape.</summary>
    public bool CanHave(ISceneDocument scene, Guid thing, AssetEntry asset, string? look) => RowsFor(asset, look).Any(row => row.Text("on") is not null && IsFor(row, scene, thing));

    /// <summary>Whether a file can be given to one surface of a thing.</summary>
    public bool GoesOnSurfaces(AssetEntry asset, string? look) => RowsFor(asset, look, onSurface: true).Any();

    /// <summary>Whether a file goes onto a thing that is there, rather than becoming one of its own: a material, or a script.</summary>
    public bool IsGiven(AssetEntry asset, string? look) => RowFor(asset, look) is { } row ? row.Text("on") is not null : PartsIn(asset).Count > 0;

    /// <summary>Whether the file is the scene itself, which would stand in itself without an end.</summary>
    public static bool IsItself(ISceneDocument scene, AssetEntry asset) => scene.Path.Replace('\\', '/').EndsWith("/" + asset.Path, StringComparison.OrdinalIgnoreCase);

    /// <summary>What a file becomes: the components of a new thing, or null where it becomes none.</summary>
    public JsonObject? MadeOf(AssetEntry asset, string? look) => RowFor(asset, look) is { } row ? MadeBy(row, asset) : null;

    private static JsonObject? MadeBy(PluginRow row, AssetEntry asset, string? surface = null) =>
        row.Text("json") is { } json ? JsonNode.Parse(json.Replace(Asset, asset.Id.ToString()).Replace($"\"{Surface}\"", SceneJson.Text(surface ?? "")))!.AsObject() : null;

    /// <summary>Whether a row is for what a thing has, or for no thing that is there at all.</summary>
    private static bool IsFor(PluginRow row, ISceneDocument scene, Guid thing) => row.Text("on") is not { } needed || needed.Split(' ').Any(part => scene.ValueOf(thing, part) is not null);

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

    /// <summary>The engine's plugin that a file is read with; null where it needs none.</summary>
    /// <param name="path">Of any form: it goes by its ending.</param>
    public static string? ReaderOf(IEditorContext editor, string path) =>
        editor.Rows<AssetKindAttribute>().FirstOrDefault(row => row.Text("needs") is not null && FieldHints.HasEnding(path, row.Text("endings")))?.Text("needs");

    /// <summary>Has the game use the plugins that files are read with which were just put into a scene. It is done last, as the scene is made anew by the
    /// engine that has them. Where one cannot be, the step is taken back.</summary>
    /// <param name="before">What stood to be taken back before that step (<see cref="UnfinishedSteps.FinishStep"/>).</param>
    public Task TurnOnFor(ISceneDocument scene, object? before, IReadOnlyList<AssetEntry> assets) => scene.FinishStep(before, async () =>
    {
        if (editor.FindService<IProject>() is not { IsOpen: true } project) return true;
        foreach (var needed in assets.Select(asset => ReaderOf(editor, asset.Path)).OfType<string>().Distinct())
            if (!await project.TurnOn(needed)) return false;
        return true;
    });

    /// <summary>The files without the scenes that no instance can be made of, as they are not one thing. The person is told, and offered to have them be one.</summary>
    public async Task<IReadOnlyList<AssetEntry>> WhatCanStand(IReadOnlyList<AssetEntry> assets)
    {
        var scattered = new HashSet<AssetEntry>();
        foreach (var asset in assets.Where(static asset => asset.Kind == Scene))
            if (!await IsOneThing(asset)) scattered.Add(asset);
        if (scattered.Count == 0) return assets;
        var (shell, name) = (editor.Service<Workbench.Shell>(), string.Join(", ", scattered.Select(static asset => asset.Name)));
        shell.Notify(shell.Words.Say("fluxion.thing.several-roots", ("name", name)), NoticeKind.Warning, shell.Words["fluxion.thing.several-roots.repair"], () => _ = MakeOneThing(scattered));
        return [.. assets.Where(asset => !scattered.Contains(asset))];
    }

    /// <summary>By its text as it is now, where the scene is open. One that cannot be read is told of when it is put in.</summary>
    private async Task<bool> IsOneThing(AssetEntry scene)
    {
        if (PathOf(scene) is not { } path) return true;
        if (editor.FindService<IDocuments>()?.Open.OfType<ISceneDocument>().FirstOrDefault(open => open.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } document) return SceneActions.RootsOf(document.File).Take(2).Count() < 2;
        try { return SceneGlance.IsOneThing(await File.ReadAllBytesAsync(path), out _); }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException) { return true; }
    }

    private async Task MakeOneThing(IEnumerable<AssetEntry> scenes)
    {
        var (places, words) = (new PlaceParts(editor), editor.Service<Workbench.Shell>().Words);
        foreach (var asset in scenes)
            if (PathOf(asset) is { } path && editor.FindService<IDocuments>() is { } documents && await documents.OpenWholeAsync(path) is ISceneDocument { IsGone: false } scene)
                SceneActions.PutUnderOne(scene, places, words["fluxion.thing.several-roots.repair"], scene.IsPrefab ? SceneActions.RootsOf(scene.File).First() : null, asset.Name);
    }

    private string? PathOf(AssetEntry asset) => editor.FindService<IProject>() is { IsOpen: true } project ? Path.GetFullPath(Path.Combine(project.Folder, asset.Path)) : null;

    private static async void LetGoOf(Task<IDisposable?> reading) => (await reading)?.Dispose();

    /// <summary>What was read when nothing had to be.</summary>
    private sealed class Nothing : IDisposable
    {
        public static readonly Nothing One = new();
        public void Dispose() { }
    }

    /// <summary>Gives a thing what a file stands for, with whatever else that needs.</summary>
    /// <param name="surface">The one surface of it that is given it, where there is a row for that; all of it where it is left out.</param>
    /// <returns>False where the thing cannot have it, as a material without a mesh, and nothing was done.</returns>
    public bool Give(ISceneEdit edit, ISceneDocument scene, Guid thing, AssetEntry asset, string? look, string? surface = null)
    {
        if (RowFor(asset, look) is null)
        {
            var parts = PartsIn(asset);
            foreach (var part in parts) Add(edit, scene, thing, part.Name, part.IsScript);
            return parts.Count > 0;
        }
        var rows = surface is null ? RowsFor(asset, look) : RowsFor(asset, look, onSurface: true).Concat(RowsFor(asset, look));
        if (rows.FirstOrDefault(row => IsFor(row, scene, thing)) is not { } fitting || MadeBy(fitting, asset, surface) is not { } given || given.ContainsKey(Instance)) return false;
        foreach (var (part, fields) in given)
        {
            if (scene.ValueOf(thing, part) is null) Add(edit, scene, thing, part, isScript: false, SceneJson.Of(fields));
            else foreach (var (field, value) in fields!.AsObject())
            {
                var path = $"{part}/{field}";
                edit.Set(thing, path, SceneJson.Of(value is JsonArray more && scene.ValueOf(thing, path) is { } there && JsonNode.Parse(there) is JsonArray list ? Joined(list, more) : value));
            }
        }
        return true;
    }

    /// <summary>A list with more in it. What is for the same thing as one that is there, by the first of its values, changes that one.</summary>
    private static JsonArray Joined(JsonArray list, JsonArray more)
    {
        foreach (var item in more.OfType<JsonObject>())
        {
            var (key, its) = item.First();
            if (list.OfType<JsonObject>().FirstOrDefault(other => JsonNode.DeepEquals(other[key], its)) is not { } same) list.Add(item.DeepClone());
            else foreach (var (name, value) in item) same[name] = value?.DeepClone();
        }
        return list;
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
        if (!isOneOfMany) edit.GiveFreeName(scene, added);
        return added;
    }

    /// <summary>Puts files of the project into a scene, each as what it becomes there, or gives them to a thing, as a material and a script are: read beside the
    /// window first, then done in one step, and picked. Where none fits, the person is told why.</summary>
    /// <param name="onto">The thing they are given to, where they are of that kind; null for none.</param>
    /// <param name="under">What the new ones hang from.</param>
    /// <param name="after">Behind which of its children, asked at once; behind all others where it is left out.</param>
    /// <returns>The things that are there now, or were given something.</returns>
    public async Task<IReadOnlyList<Guid>> Put(ISceneDocument scene, IReadOnlyList<AssetEntry> assets, Guid? onto = null, Guid? under = null, Func<Guid?>? after = null)
    {
        var shell = editor.Service<Workbench.Shell>();
        string Say(string act) => assets.Count == 1 ? shell.Words.Say($"fluxion.thing.put-file.{act}", ("name", assets[0].Name)) : shell.Words.Say($"fluxion.thing.put-files.{act}", ("count", assets.Count));
        bool IsThing(AssetEntry asset) => LookFor(scene, asset) is var look && !IsGiven(asset, look) && MadeOf(asset, look) is not null;

        if (await WhatCanStand(assets) is not { Count: > 0 } standing) return [];
        assets = standing;
        // The scene may be another by the time they are read, and what they are put after is asked while it is not.
        var behind = after is null ? SceneActions.LastChild(scene.File, under) : after();
        if (under is null && scene.Root is { } root) (under, behind) = (root, SceneActions.LastChild(scene.File, root));
        using var read = await ReadAhead(scene, assets.Where(asset => IsThing(asset) && !IsItself(scene, asset)).Select(asset => MadeOf(asset, LookFor(scene, asset))!), Say("reading"));
        if (read is null || scene.IsGone || editor.FindService<IDocuments>()?.Open.Contains(scene) == false || new[] { onto, under, behind }.Any(thing => thing is { } key && !scene.IsThere(key))) return [];
        var before = scene.StepToUndo;
        var things = SceneActions.PutFiles(scene, this, Say("step"), assets, onto, under, behind);
        if (things.Count > 0) await TurnOnFor(scene, before, assets);
        // Why a scene did not take one that would be a thing of its own was said by the scene.
        if (things.Count == 0 && assets.Any(asset => IsItself(scene, asset))) shell.Notify(shell.Words.Say("fluxion.thing.not-into-itself", ("name", assets[0].Name)));
        else if (things.Count == 0 && !assets.Any(IsThing)) shell.Notify(shell.Words.Say("fluxion.thing.cannot-have", ("name", assets[0].Name)));
        return things;
    }

    /// <summary>Gives a new thing the components before the others without which they do nothing.</summary>
    private JsonObject WithNeeded(JsonObject made)
    {
        var needed = made.ContainsKey(Instance) ? [] : made.SelectMany(part => Looks.NeededBy(part.Key, made.ContainsKey)).Distinct().ToList();
        for (var index = 0; index < needed.Count; index++) made.Insert(index, needed[index], new JsonObject());
        return made;
    }

    /// <summary>Adds a component or a script to a thing, and before it those it does nothing without.</summary>
    /// <param name="part">Its name, or what a script goes by that a plugin describes (<see cref="ICode.NameOf"/>).</param>
    /// <param name="json">Its fields; the standard ones where they are left out.</param>
    public void Add(IFieldEdit edit, IThingOwner owner, Guid thing, string part, bool isScript, string? json = null)
    {
        if (isScript)
        {
            json ??= Described?.JsonOf(part) ?? $"{{ \"{PartOf.ScriptType}\": {SceneJson.Text(part)} }}";
            var type = Described?.Knows(part)?.Type ?? part;
            var scripts = owner.PartsOf(thing).Where(each => each is { IsScript: true, IsTakenOff: false }).ToList();
            // What a scene says of an instance goes by the scripts' types, and what a thing of its own has is a list.
            if (!owner.HasScriptPlaces(thing)) edit.Set(thing, PartOf.ByType(type, scripts.Count(each => each.Name == type)), json);
            else if (scripts.Count > 0) edit.Set(thing, $"{PartOf.Scripts}/{scripts.Count}", json);
            else edit.Set(thing, PartOf.Scripts, $"[{json}]");
            return;
        }
        if (owner.ValueOf(thing, part) is not null) return;
        foreach (var needed in Looks.NeededBy(part, has => owner.ValueOf(thing, has) is not null)) edit.Set(thing, needed, "{}");
        edit.Set(thing, part, json ?? "{}");
    }
}
