// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.SceneText;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>Something open in a tab that is edited, undone and saved: a scene, a material, a table. Each has one history of its
/// own.</summary>
public interface IDocument
{
    /// <summary>Its file, whole; also what tells it from others. A new one that was never saved has a name instead.</summary>
    string Path { get; }
    string Title { get; }
    bool IsChanged { get; }
    /// <summary>The name of the step that is taken back next; null where there is none.</summary>
    string? NextUndo { get; }
    string? NextRedo { get; }
    /// <summary>What stands for these two steps, for who goes with one of them: the same thing, by its Equals, for as long as the document has that
    /// step, and another for every other one. Their names, where the document tells no more than that.</summary>
    object? StepToUndo => NextUndo;
    object? StepToRedo => NextRedo;

    /// <returns>False where nothing was taken back: there is no step, or something must be undone elsewhere first, which the
    /// person is then told.</returns>
    bool Undo();
    bool Redo();
    void Save();

    /// <summary>What it stood on is gone, as when its plugin was switched off: it is let go of without being asked anything.</summary>
    bool IsGone => false;

    /// <summary>Gives all of it as it would be saved now, to be written to a file of another name; null for one that belongs to the file it is of.</summary>
    Func<byte[]>? ToBytes => null;

    /// <summary>Has it go on with its file at another path, to which that was moved or renamed, with its history and what is not saved; null for one
    /// that cannot. Ask <see cref="IDocuments.Moved"/> for it, which tells all others.</summary>
    Action<string>? GoTo => null;

    /// <summary>What a program would read in place of its files on the disk, for the game to be played with it: none where all is saved.</summary>
    IReadOnlyList<UnsavedFile> Unsaved => [];

    /// <summary>How far it is with what goes on being read after it was opened; null when all is here.</summary>
    WorkProgress? Loading => null;

    /// <summary>Whether it is shown in a tab of its own. One without is shown elsewhere, as the settings of files are in the inspector,
    /// and is saved, undone and asked about like the others.</summary>
    bool HasTab => true;

    /// <summary>When it was changed last, in UTC, for what is undone to be the newest where two things are worked on at once; null where it does not say.</summary>
    DateTime? ChangedAt => null;

    /// <summary>Its content, its title or whether it is saved has become another. Raised once for each step.</summary>
    event Action? Changed;
}

/// <summary>A file as it would be saved now.</summary>
/// <param name="Path">Whole.</param>
public readonly record struct UnsavedFile(string Path, byte[] Bytes);

/// <summary>All that is open, whatever its kind. Service.</summary>
public interface IDocuments
{
    IReadOnlyList<IDocument> Open { get; }
    /// <summary>The one worked on last, which menus and keys go to.</summary>
    IDocument? Active { get; }
    ISceneDocument? ActiveScene => Active as ISceneDocument;

    /// <summary>Opens a file of the project with the plugin that knows its kind, or shows it where it is open.</summary>
    /// <returns>Null where it cannot be opened; the person is told why.</returns>
    IDocument? OpenFile(string path);
    /// <summary>The same without holding the window up: the file is read beside it, for kinds that can (<see cref="IDocumentKind.OpenAsync"/>).</summary>
    Task<IDocument?> OpenFileAsync(string path) => Task.FromResult(OpenFile(path));
    /// <summary>Whether <see cref="OpenFileAsync"/> is reading this file and its document is not there yet.</summary>
    bool IsReading(string path) => false;
    /// <summary>The whole paths of what <see cref="OpenFileAsync"/> is reading and whose documents are not there yet.</summary>
    IReadOnlyCollection<string> Reading => [];
    /// <summary>Opens a file and waits until all of it is there (<see cref="IDocument.Loading"/>), for who needs more of it than its text.</summary>
    /// <returns>Null where it cannot be opened, or was closed meanwhile.</returns>
    async Task<IDocument?> OpenWholeAsync(string path)
    {
        const int LookAgain = 30;
        var document = await OpenFileAsync(path);
        while (document is { Loading: not null, IsGone: false } && Open.Contains(document)) await Task.Delay(LookAgain);
        return document is not null && Open.Contains(document) ? document : null;
    }
    void Activate(IDocument document);
    /// <summary>Closes it, after asking what to do with what is not saved.</summary>
    /// <returns>False where the person thought better of it. It is done at once where there is nothing to ask.</returns>
    Task<bool> Close(IDocument document);
    /// <summary>Closes all of them, after one question for all that is not saved; false leaves all of them open.</summary>
    Task<bool> CloseAll();
    /// <summary>Makes a new one of a kind, which is on the disk only when it is saved.</summary>
    /// <param name="kind">The whole id of its <see cref="DocumentKindAttribute"/>, <c>fluxion.scene.scene</c>.</param>
    IDocument? New(string kind);
    /// <summary>Takes in and shows one that a plugin made in its own way, as out of work that was not saved.</summary>
    /// <param name="kind">The whole id of its kind.</param>
    void Take(string kind, IDocument document);

    /// <summary>Saves one as a person does: one that was never saved is asked for a file first, and what goes wrong is told.</summary>
    /// <returns>Whether all of it is in its file.</returns>
    bool Save(IDocument document)
    {
        document.Save();
        return !document.IsChanged;
    }

    /// <summary>Asks for another file and has the document go on there; false where that was thought better of, or where it cannot.</summary>
    Task<bool> SaveAs(IDocument document) => Task.FromResult(false);

    /// <summary>The file of an open one was moved or renamed: it goes on there, in the same tab. Only for one that can (<see cref="IDocument.GoTo"/>).</summary>
    /// <param name="path">Where its file is now, whole.</param>
    void Moved(IDocument document, string path) { }

    /// <summary>One was opened or closed.</summary>
    event Action? Changed;
    event Action? ActiveChanged;
    /// <summary>Something else is picked in the active one, or another one is active.</summary>
    event Action? SelectionChanged;
}

/// <summary>On a class that is an <see cref="IDocumentKind"/>: opens files with these endings.</summary>
/// <param name="endings">With a space between each: <c>.scene.json .json</c>.</param>
public sealed class DocumentKindAttribute(string id, string endings) : Plugins.Kernel.RowAttribute(id)
{
    public string Endings { get; } = endings;
    /// <summary>The whole id of the panel that shows one, as <c>fluxion.view.view</c>. It is opened in a tab of its own for each
    /// document, with the document's path as its <see cref="Workbench.Docking.DockTab.State"/>, and is best a
    /// <see cref="DocumentPanel"/>. Where no plugin gives that panel, or none is named, a plain one stands in for it.</summary>
    public string? Panel { get; set; }
    /// <summary>Whether <see cref="IDocumentKind.New"/> makes one, so that the menu offers it.</summary>
    public bool CanBeNew { get; set; }
}

public interface IDocumentKind
{
    /// <summary>Whether it knows this file: an ending may belong to several kinds.</summary>
    bool Knows(string path);
    IDocument Open(string path);
    /// <summary>Opens it with the file read beside the window. It is asked, and gives the document, on the window's thread; what is still
    /// missing then is told by <see cref="IDocument.Loading"/>.</summary>
    Task<IDocument> OpenAsync(string path, CancellationToken stop) => Task.FromResult(Open(path));
    /// <summary>A new one that is in no file yet; null where this kind cannot be made here.</summary>
    IDocument? New() => null;
}

/// <summary>A panel that shows one document: which one its tab's state says. Its title, its dot for what is not saved and the
/// question before it is closed are the document's.
/// <code>
/// [Panel("view", Several = true, Home = DockHome.Middle, KeyPlace = "view")]
/// public sealed class ViewPanel(IDocuments documents) : DocumentPanel(documents)
/// </code></summary>
public abstract class DocumentPanel(IDocuments documents) : Workbench.Panel
{
    protected IDocuments Documents { get; } = documents;
    /// <summary>What it shows; null when its document is closed, or not open yet.</summary>
    public IDocument? Document => Documents.Open.FirstOrDefault(document => document.Path == Tab.State);
    public override string? Title => Document?.Title;
    public override bool IsChanged => Document?.IsChanged ?? false;

    public override bool MayClose()
    {
        if (Document is not { } document) return true;
        // Where there is something to ask, the documents close the tab when it is answered.
        _ = Documents.Close(document);
        return false;
    }
}

/// <summary>A scene that is open: its file's text, which is the truth and what is saved, and a world made from it to look at,
/// in which nothing of the game runs. Entities go by their UUIDs, which outlive undoing, deleting and loading again.</summary>
public interface ISceneDocument : IFieldOwner
{
    /// <summary>The text. It is read freely, and changed through <see cref="Edit"/> alone, so that the world follows.</summary>
    SceneFile File { get; }
    /// <summary>The files the scene names are still being read: the text is there, and the world is empty until
    /// <see cref="SceneChanged"/> says that it was loaded.</summary>
    bool IsLoading => Loading is not null;
    /// <summary>What is seen. It is another object after the scene was loaded again: ask for it each time.</summary>
    GameWorld World { get; }
    ISelection Selection { get; }
    /// <summary>What is wrong in the scene, each at its entity.</summary>
    IReadOnlyList<SceneProblem> Problems { get; }

    /// <summary>Begins a change, one step to undo however much is done in it. One at a time can be open.
    /// <code>
    /// using var edit = scene.Edit("Dim the lamps");
    /// foreach (var lamp in scene.Selection.Entities) edit.Set(lamp, "SpotLight3D/intensity", "900");
    /// edit.Commit();
    /// </code></summary>
    new ISceneEdit Edit(string name);
    /// <summary>Takes back a change that somebody began and will not end, as a tool that threw while it was dragged: another can begin then.</summary>
    void CancelEdit() { }

    /// <summary>Has the files be read beside the window that things are made of which are about to be added, so that the window does not stand
    /// still when they are.</summary>
    /// <param name="things">As <see cref="ISceneEdit.Add"/> will be given them.</param>
    /// <returns>What holds them once they are there, to be let go of when they were added; null where there is nothing to hold.</returns>
    Task<IDisposable?> ReadAheadAsync(string things) => Task.FromResult<IDisposable?>(null);
    IFieldEdit IFieldOwner.Edit(string name) => Edit(name);

    /// <summary>What this scene says at a path of one of its things, or of one inside an instance.</summary>
    string? IFieldOwner.Json(Guid entity, string path) => File.Find(entity)?.Json(path);
    IReadOnlyList<UnsavedFile> IDocument.Unsaved => IsChanged ? [new(Path, File.ToBytes())] : [];

    /// <summary>The components and scripts of a thing, in the order of the file: for an instance and what is inside one also those that
    /// its own file gives.</summary>
    IReadOnlyList<PartOf> PartsOf(Guid entity) => PartOf.In(File.Find(entity));

    /// <summary>The whole of a thing, as if the scene had all of it written: of an instance and of what is inside one also what its own file gives,
    /// with the scene's changes done in it. Null where the thing is not there. What the scene's text itself says is in <see cref="File"/>.</summary>
    SceneEntity? TextOf(Guid thing) => File.Find(thing);

    /// <summary>The instance a thing is inside of, the outermost, which the scene's text has; null for what the text has itself.</summary>
    Guid? InstanceAround(Guid thing) => null;

    /// <summary>The files a thing comes from, that of the outermost instance first; none for what only the scene has.</summary>
    IReadOnlyList<InstanceSource> SourcesOf(Guid thing) => [];

    /// <summary>What a thing is called in one of the files it comes from, when that is opened by itself. Null for a thing that is not from it,
    /// and in a model, where things have no UUIDs.</summary>
    Guid? CalledIn(InstanceSource source, Guid thing) => null;

    /// <summary>The path a difference has in one of the files its thing comes from. Null where it cannot be written there: a scene between the
    /// two says it otherwise, or adds what it is in, so that it would not be seen here.</summary>
    string? PathIn(InstanceSource source, InstanceDifference difference) => null;

    /// <summary>What the scene has otherwise in a thing than its file; for an instance also in all that is inside it. Where the instance stands
    /// and what it is called is its own and no difference.</summary>
    IReadOnlyList<InstanceDifference> DifferencesOf(Guid thing) => [];

    /// <summary>What the scene has an instance be without; it can be brought back with <see cref="ISceneEdit.PutBack"/>.</summary>
    IReadOnlyList<TakenOut> TakenOutOf(Guid instance) => [];

    /// <summary>A step was done, undone or redone, or an open edit has moved something: what is in it, so that only what shows
    /// one of these is made anew.</summary>
    event Action<SceneChange>? SceneChanged;

    /// <summary>The entity in the world; one that is not alive where there is none, as while its instance's file is missing.</summary>
    Entity InWorld(Guid entity);

    /// <summary>The UUID of an entity of the world. One inside an instance has one too, though the scene's text has it not.</summary>
    Guid? Of(EntityId entity);
}

/// <summary>An open change of a scene, seen in the world at once. Let go of without a commit it leaves nothing.</summary>
public interface ISceneEdit : IFieldEdit
{
    /// <summary>Gives several fields of one object at once and takes away those that are null, as the chunks of a tile map's
    /// <c>cells</c>: the text is gone over once, however many there are.</summary>
    /// <param name="isInWorld">The world has them already, as after a stroke that was painted there: it is not read again.</param>
    void SetWithin(Guid entity, string path, IReadOnlyList<KeyValuePair<string, string?>> values, bool isInWorld = false)
    {
        foreach (var (field, json) in values)
            if (json is null) Remove(entity, $"{path}/{field}");
            else Set(entity, $"{path}/{field}", json);
    }
    /// <summary>Adds entities from their JSON, one or a list, as <see cref="SceneEdit.Add"/> does.</summary>
    IReadOnlyList<Guid> Add(string json, Guid? parent, Guid? after);
    void Delete(Guid entity);
    /// <summary>Deletes many as one after the other would be, without going over the scene again for each.</summary>
    /// <param name="entities">None may hang from another of them.</param>
    void Delete(IReadOnlyCollection<Guid> entities)
    {
        foreach (var entity in entities) Delete(entity);
    }
    void Move(Guid entity, Guid? parent, Guid? after);
    /// <summary>Gives a field or a component another key, in its place and with its value as it is.</summary>
    /// <param name="path">As <c>scripts/0/Health</c>.</param>
    void RenameKey(Guid entity, string path, string newKey) => throw new NotSupportedException();
    /// <summary>Puts an item of a list, as <c>scripts</c>, to another place in it; the others keep every byte.</summary>
    void MoveItem(Guid entity, string path, int from, int to) => throw new NotSupportedException();

    /// <summary>Has an instance, or a thing inside one, be as its own file says again: a field, a component or a script that was changed, added or taken
    /// off, or with no path all of the thing. One that was taken out comes back. Where an instance stands and what it is called stays.</summary>
    void PutBack(Guid thing, string path = "") => throw new NotSupportedException();
    /// <returns>Null when nothing was changed, or when the edit was refused, as one that would have a scene stand in itself: then nothing of it is
    /// done, <see cref="Add"/> gives nothing, and the person was told why.</returns>
    new SceneStep? Commit();
    void IFieldEdit.Commit() => Commit();
}

/// <summary>A component or a script of a thing.</summary>
/// <param name="Path">Where it is: <c>SpotLight3D</c>, <c>scripts/0</c>. A script of an instance and of what is inside one goes by its type and by
/// its number among those of the type, <c>scripts/Game.Door#2</c>, as the file it is from has no places in this one.</param>
/// <param name="Name">What a scene names it by.</param>
/// <param name="IsOwn">This scene has it, rather than the file of the instance.</param>
/// <param name="IsTakenOff">The instance's file has it, and this scene takes it away.</param>
public readonly record struct PartOf(string Path, string Name, bool IsScript, bool IsOwn = true, bool IsTakenOff = false)
{
    public const string Scripts = "scripts", ScriptType = "type";
    /// <summary>What a script is called whose scene does not say what it is.</summary>
    public const string Unnamed = "?";
    private const char NumberMark = '#';
    /// <summary>What stands beside the components of a thing and is none.</summary>
    private static readonly HashSet<string> NoComponents = [Scripts, SceneTools.Locked, SceneTools.Icon, "enabled", "groups", "removed", "removed_groups", "children", "changes", "connections"];
    /// <summary>Whether a key of a thing is a component, rather than something the scene keeps beside them, as its groups.</summary>
    public static bool IsComponent(string key) => !NoComponents.Contains(key);

    /// <summary>Those a thing has by its scene's text alone.</summary>
    public static IReadOnlyList<PartOf> In(SceneEntity? text)
    {
        if (text is null) return [];
        var parts = text.Parts.Where(IsComponent).Select(part => new PartOf(part, part, IsScript: false)).ToList();
        for (var index = 0; ScriptAt(text, index) is { } type; index++) parts.Add(new($"{Scripts}/{index}", type, IsScript: true));
        return parts;
    }

    /// <summary>The path of a script by its type, <c>scripts/Game.Door#2</c> for the second of it. Any thing's can be asked for so.</summary>
    /// <param name="nth">0 for the first of its type.</param>
    public static string ByType(string type, int nth) => nth == 0 ? $"{Scripts}/{type}" : $"{Scripts}/{type}{NumberMark}{nth + 1}";

    /// <summary>What a path made by <see cref="ByType"/> leads to, with the rest of the path; null for any other path.</summary>
    public static (string Type, int Nth, string Field)? ScriptIn(string path)
    {
        if (!path.StartsWith(Scripts + "/", StringComparison.Ordinal)) return null;
        var name = path[(Scripts.Length + 1)..];
        var end = name.IndexOf('/');
        var rest = end < 0 ? "" : name[(end + 1)..];
        if (end >= 0) name = name[..end];
        if (int.TryParse(name, out _)) return null;
        var mark = name.LastIndexOf(NumberMark);
        return mark > 0 && int.TryParse(name.AsSpan(mark + 1), out var number) && number > 0 ? (name[..mark], number - 1, rest) : (name, 0, rest);
    }

    /// <summary>The path in a text that a path made by <see cref="ByType"/> leads to; any other as it is. Null where the thing has no such script.</summary>
    public static string? PathIn(SceneEntity text, string path)
    {
        if (ScriptIn(path) is not { } script) return path;
        var left = script.Nth;
        for (var index = 0; ScriptAt(text, index) is { } type; index++)
            if (type == script.Type && left-- == 0) return $"{Scripts}/{index}" + (script.Field.Length > 0 ? "/" + script.Field : "");
        return null;
    }

    /// <summary>What a script is, by its place among those of a thing; null where there is none.</summary>
    public static string? ScriptAt(SceneEntity text, int index) => text.Json($"{Scripts}/{index}") is null ? null
        : SceneJson.Read(text.Json($"{Scripts}/{index}/{ScriptType}")) is JsonValue name && name.GetValueKind() == JsonValueKind.String ? name.GetValue<string>() : Unnamed;
}

/// <summary>A version of a file that was saved over.</summary>
/// <param name="Saved">When it was, in this computer's time.</param>
/// <param name="File">Where it is kept.</param>
public sealed record OlderVersion(DateTime Saved, string File);

/// <summary>Where the versions of files are that were saved over.</summary>
public static class OlderVersions
{
    /// <summary>How many of each file are kept, unless the person's settings say otherwise.</summary>
    public const int UsuallyKept = 10;
    public const string KeptSetting = "fluxion.scene.versions-kept";
    /// <summary>How the engine's saving calls them, by their time in UTC.</summary>
    private const string TimeFormat = "yyyy-MM-dd HH-mm-ss-fffffff";

    /// <summary>Those of a file, the newest first.</summary>
    public static IReadOnlyList<OlderVersion> Of(string ownFolder, string path)
    {
        var folder = System.IO.Path.Combine(FolderOf(ownFolder, path), System.IO.Path.GetFileName(path));
        if (!Directory.Exists(folder)) return [];
        var found = new List<OlderVersion>();
        foreach (var file in Directory.EnumerateFiles(folder))
            if (DateTime.TryParseExact(System.IO.Path.GetFileNameWithoutExtension(file), TimeFormat, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var saved)) found.Add(new(saved, file));
        return [.. found.OrderByDescending(version => version.Saved)];
    }

    /// <summary>The folder for those of a file: files of one name in different folders have different ones.</summary>
    /// <param name="ownFolder">The project's <see cref="IProject.OwnFolder"/>.</param>
    public static string FolderOf(string ownFolder, string path) => FolderFor(ownFolder, System.IO.Path.GetDirectoryName(path)!);

    /// <summary>The one for all files that lie in a folder.</summary>
    private static string FolderFor(string ownFolder, string folder)
    {
        const int Letters = 12;
        var name = System.Text.Encoding.UTF8.GetBytes(folder.ToUpperInvariant());
        return System.IO.Path.Combine(ownFolder, "versions", Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(name))[..Letters]);
    }

    /// <summary>Has those of a file, or of all that lies in a folder, go along to where that was moved or renamed. What somebody holds just now
    /// stays where it was.</summary>
    /// <param name="from">Where it was, whole.</param>
    /// <param name="to">Where it is by now.</param>
    public static void Follow(string ownFolder, string from, string to)
    {
        try
        {
            if (!Directory.Exists(System.IO.Path.Combine(ownFolder, "versions"))) return;
            if (!Directory.Exists(to)) Move(System.IO.Path.Combine(FolderOf(ownFolder, from), System.IO.Path.GetFileName(from)), System.IO.Path.Combine(FolderOf(ownFolder, to), System.IO.Path.GetFileName(to)));
            else
                foreach (var folder in (string[])[to, .. Directory.EnumerateDirectories(to, "*", SearchOption.AllDirectories)])
                    Move(FolderFor(ownFolder, from + folder[to.Length..]), FolderFor(ownFolder, folder));
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A folder goes to another place, or into the folder that is there.</summary>
    private static void Move(string from, string to)
    {
        if (!Directory.Exists(from) || from.Equals(to, StringComparison.OrdinalIgnoreCase)) return;
        if (!Directory.Exists(to))
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to)!);
            Directory.Move(from, to);
            return;
        }
        foreach (var folder in Directory.GetDirectories(from)) Move(folder, System.IO.Path.Combine(to, System.IO.Path.GetFileName(folder)));
        // They are called by their times: one of the same is the same.
        foreach (var file in Directory.GetFiles(from)) File.Move(file, System.IO.Path.Combine(to, System.IO.Path.GetFileName(file)), overwrite: true);
        Directory.Delete(from);
    }
}

/// <summary>What a step or a moment of an open edit touched.</summary>
/// <param name="Entities">Those whose own text is another.</param>
/// <param name="TreeChanged">Entities came, went, moved or were renamed.</param>
/// <param name="LoadedAgain">Everything may be another: the file was read again.</param>
/// <param name="IsOpen">The edit goes on, as while something is dragged.</param>
public sealed record SceneChange(IReadOnlyCollection<Guid> Entities, bool TreeChanged, bool LoadedAgain, bool IsOpen);

/// <summary>What is picked in a scene, in the order it was picked.</summary>
public interface ISelection
{
    IReadOnlyList<Guid> Entities { get; }
    /// <summary>The last one picked, which the others are moved and turned by.</summary>
    Guid? Main => Entities.Count > 0 ? Entities[^1] : null;
    bool Contains(Guid entity);
    /// <summary>Picks these and nothing else.</summary>
    void Set(params IEnumerable<Guid> entities);
    event Action? Changed;
}

public static class Selections
{
    extension(ISelection selection)
    {
        public void Clear() => selection.Set();

        public void Add(Guid entity)
        {
            if (selection.Main != entity) selection.Set([.. selection.Entities.Where(other => other != entity), entity]);
        }

        /// <summary>Picks it too, or no more, as Ctrl and a click do.</summary>
        public void Toggle(Guid entity) => selection.Set(selection.Contains(entity) ? selection.Entities.Where(other => other != entity) : [.. selection.Entities, entity]);

        /// <summary>Those that hang from no other picked one: what is moved, copied or deleted, as the others go along.</summary>
        public IReadOnlyList<Guid> Topmost(SceneFile file)
        {
            bool HangsFromOne(Guid entity)
            {
                // Counted, as a broken file may hang things in a circle.
                var parent = file.Find(entity)?.Parent;
                for (var steps = 0; parent is { } above && steps < file.Entities.Count; steps++)
                {
                    if (selection.Contains(above)) return true;
                    parent = file.Find(above)?.Parent;
                }
                return false;
            }
            return [.. selection.Entities.Where(entity => !HangsFromOne(entity))];
        }
    }
}

/// <summary>Work on scenes that was not saved when the editor ended without being closed. Service.</summary>
public interface ILostWork
{
    /// <param name="ownFolder">A project's <see cref="IProject.OwnFolder"/>, which need not be the open one's.</param>
    /// <returns>What can be given back there, the newest first.</returns>
    IReadOnlyList<LostWork> In(string ownFolder);

    /// <summary>Opens a scene of the open project with that work done in it, not saved yet.</summary>
    /// <param name="withoutLast">Without its last step, should that be what ended the editor.</param>
    IDocument? Restore(LostWork work, bool withoutLast);
    /// <summary>The same with the work read beside the window.</summary>
    Task<IDocument?> RestoreAsync(LostWork work, bool withoutLast) => Task.FromResult(Restore(work, withoutLast));

    /// <summary>The scene stays as it is saved. The work is put aside and asked about no more.</summary>
    void PutAside(LostWork work);
}
