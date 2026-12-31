// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.SceneText;
using Fluxion.Workbench;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>Steps that can be taken back and done again.</summary>
public interface ISteps
{
    /// <summary>The name of the step that is taken back next; null where there is none.</summary>
    string? NextUndo { get; }
    string? NextRedo { get; }
    /// <summary>The names of all steps that can be taken back, the oldest first. One that does not say has the nearest alone.</summary>
    IReadOnlyList<string> Done => NextUndo is { } step ? [step] : [];
    /// <summary>Those that can be done again, the next one first.</summary>
    IReadOnlyList<string> Undone => NextRedo is { } step ? [step] : [];
    /// <summary>What stands for these two steps, for who goes with one of them: the same thing, by its Equals, for as long as the document has that
    /// step, and another for every other one. Their names, where the document tells no more than that.</summary>
    object? StepToUndo => NextUndo;
    object? StepToRedo => NextRedo;
    /// <summary>When the step that is taken back next was done, in UTC, for the newest to be taken back first where several things are worked on at once; null
    /// where it does not say.</summary>
    DateTime? UndoAt => null;
    /// <summary>When the step that is done again next was done at first.</summary>
    DateTime? RedoAt => null;
    /// <summary>The same for each of <see cref="Done"/>; empty where it says no more than that.</summary>
    IReadOnlyList<DateTime> DoneAt => [];
    /// <summary>The same for each of <see cref="Undone"/>.</summary>
    IReadOnlyList<DateTime> UndoneAt => [];

    /// <returns>False where nothing was taken back: there is no step, or something must be undone elsewhere first, which the
    /// person is then told.</returns>
    bool Undo();
    bool Redo();
}

/// <summary>Something open in a tab that is edited, undone and saved: a scene, a material, a table. Each has one history of its
/// own.</summary>
public interface IDocument : ISteps
{
    /// <summary>Its file, whole; also what tells it from others. A new one that was never saved has a name instead.</summary>
    string Path { get; }
    string Title { get; }
    bool IsChanged { get; }
    void Save();

    /// <summary>What it stood on is gone, as when its plugin was switched off: it is let go of without being asked anything.</summary>
    bool IsGone => false;

    /// <summary>Gives all of it as it would be saved now, to be written to a file of another name; null for one that belongs to the file it is of.</summary>
    Func<byte[]>? ToBytes => null;

    /// <summary>Saves what is changed in it besides its own file, as how a picture of it is cut, before it goes on under another name.</summary>
    void SaveBeside() { }

    /// <summary>Has it go on with its file at another path, to which that was moved or renamed, with its history and what is not saved; null for one
    /// that cannot. Ask <see cref="IDocuments.Moved"/> for it, which tells all others.</summary>
    Action<string>? GoTo => null;

    /// <summary>What a program would read in place of its files on the disk, for the game to be played with it: none where all is saved.</summary>
    IReadOnlyList<UnsavedFile> Unsaved => [];

    /// <summary>How far it is with what goes on being read after it was opened; null when all is here.</summary>
    WorkProgress? Loading => null;

    /// <summary>Lets go of what can be made again from its text, as nobody looks at it and memory is short: the text, its steps and what is not saved stay.</summary>
    /// <returns>False where there is nothing of the kind, or it is being worked on.</returns>
    bool Sleep() => false;
    /// <summary>Whether it was let go of so. <see cref="Loading"/> says then too that not all is here, and nothing is read until <see cref="Wake"/>.</summary>
    bool IsAsleep => false;
    /// <summary>Has it be made again where it is asleep: said by whoever shows it or needs all of it.</summary>
    void Wake() { }

    /// <summary>Whether it is shown in a tab of its own. One without is shown elsewhere, as the settings of files are in the inspector,
    /// and is saved, undone and asked about like the others.</summary>
    bool HasTab => true;

    /// <summary>Whether the scene in front is still the one that is worked on while this is: so it is for a line of time below the scene that it
    /// moves things of.</summary>
    bool KeepsScene => false;

    /// <summary>A person opens its file: one that had no tab as long as only a value of it was changed elsewhere gets one from here on.</summary>
    void Opened() { }

    /// <summary>What undo and redo go to while it is worked on: its own steps, and those of what takes its changes meanwhile.</summary>
    IReadOnlyList<ISteps> StepsNow => [this];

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
    /// <summary>The scene worked on last: it stays while another kind of document is in front, as what the tree and the inspector show. Null only while no scene is open.</summary>
    ISceneDocument? LastScene => ActiveScene ?? Open.OfType<ISceneDocument>().LastOrDefault();
    /// <summary>All that is worked on as one now, what is active among it: what is open without a tab, as the settings of files; or a scene and what is seen below it that moves
    /// things of it (<see cref="IDocument.KeepsScene"/>). It is saved together, and its steps are taken back in one row.</summary>
    IReadOnlyList<IDocument> Together => Active is { } active ? [active] : [];
    /// <summary>The steps of all that in the order they were done, in whichever it was; null where they are those of the active one alone.</summary>
    ISteps? Beside => Active is { HasTab: false } active ? active : null;

    /// <summary>Opens a file of the project with the plugin that knows its kind, or shows it where it is open.</summary>
    /// <returns>Null where it cannot be opened; the person is told why.</returns>
    IDocument? OpenFile(string path);
    /// <summary>The same without holding the window up: the file is read beside it, for kinds that can (<see cref="IDocumentKind.OpenAsync"/>).</summary>
    Task<IDocument?> OpenFileAsync(string path) => Task.FromResult(OpenFile(path));
    /// <param name="inFront">False for one that is not to come forward: its tab stands behind the others, and what is worked on stays that.</param>
    Task<IDocument?> OpenFileAsync(string path, bool inFront) => OpenFileAsync(path);
    /// <summary>Whether a plugin opens files like this one here, by its name alone.</summary>
    bool Opens(string path) => false;
    /// <summary>Whether <see cref="ShowAsync"/> shows the places of this file.</summary>
    bool ShowsPlacesIn(string path) => false;
    /// <summary>Opens a file here and shows a place in it, where its kind can (<see cref="IDocumentKind.ShowsPlacesIn"/>).</summary>
    /// <returns>False where nothing here does, or the file could not be opened.</returns>
    Task<bool> ShowAsync(TextPlace place) => Task.FromResult(false);
    /// <summary>What a link to a place says: the word <c>.place</c> of the kind of its file where it has one, as "Show the node", else the file's name and the line.</summary>
    string LinkTo(TextPlace place) => TextPlaces.NameOf(place);
    /// <summary>Whether <see cref="OpenFileAsync"/> is reading this file and its document is not there yet.</summary>
    bool IsReading(string path) => false;
    /// <summary>The whole paths of what <see cref="OpenFileAsync"/> is reading and whose documents are not there yet.</summary>
    IReadOnlyCollection<string> Reading => [];
    /// <summary>Opens a file and waits until all of it is there (<see cref="IDocument.Loading"/>), for who needs more of it than its text.</summary>
    /// <returns>Null where it cannot be opened, or was closed meanwhile.</returns>
    Task<IDocument?> OpenWholeAsync(string path) => OpenWholeAsync(path, inFront: true);
    /// <param name="inFront">False for one that is not to come forward, whether it is open already or not.</param>
    async Task<IDocument?> OpenWholeAsync(string path, bool inFront)
    {
        const int LookAgain = 30;
        var document = await OpenFileAsync(path, inFront);
        document?.Wake();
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
    /// <summary>The same for one that is not to come forward, as it is changed together with the document that is worked on.</summary>
    void TakeBehind(string kind, IDocument document) => Take(kind, document);
    /// <summary>Takes in several at once, as where one value was given to many files. The last is the one worked on.</summary>
    void Take(string kind, IReadOnlyList<IDocument> documents)
    {
        foreach (var document in documents) Take(kind, document);
    }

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
    /// <summary>Something else is picked in <see cref="LastScene"/>, or that is another one.</summary>
    event Action? SelectionChanged;
}

/// <summary>On a class that is an <see cref="IDocumentKind"/>: opens files with these endings.</summary>
/// <param name="endings">With a space between each: <c>.scene.json .json</c>. With <c>*</c> its <see cref="IDocumentKind.Knows"/> is asked about every file.</param>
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
    /// <summary>Whether a line of this file is best shown on the page that opens here, as one with a mistake: else it is shown in the person's editor for code.
    /// The document says so further where it is an <see cref="IShowsPlaces"/>.</summary>
    bool ShowsPlacesIn(string path) => false;
}

/// <summary>On a document whose page goes to a line of its file.</summary>
public interface IShowsPlaces
{
    void Show(TextPlace place);
}

/// <summary>The steps of several as one row: what was done last is taken back first, whichever it was in. For what a person sees as one thing, as the text of a page
/// and the values beside it.</summary>
/// <param name="all">Gives them, each time anew.</param>
public sealed class StepsTogether(Func<IEnumerable<ISteps>> all) : ISteps
{
    private ISteps? LastDone => all().Where(static steps => steps.NextUndo is not null).MaxBy(static steps => steps.UndoAt ?? default);
    /// <summary>What was taken back last is what was done first among all that was taken back.</summary>
    private ISteps? LastUndone => all().Where(static steps => steps.NextRedo is not null).MinBy(static steps => steps.RedoAt ?? default);

    public string? NextUndo => LastDone?.NextUndo;
    public string? NextRedo => LastUndone?.NextRedo;
    public IReadOnlyList<string> Done => [.. DoneInRow().Select(static step => step.Name)];
    public IReadOnlyList<string> Undone => [.. UndoneInRow().Select(static step => step.Name)];
    public IReadOnlyList<DateTime> DoneAt => [.. DoneInRow().Select(static step => step.At)];
    public IReadOnlyList<DateTime> UndoneAt => [.. UndoneInRow().Select(static step => step.At)];

    private IEnumerable<(string Name, DateTime At)> DoneInRow() =>
        InRow([.. all().Select(static steps => WithTimes([.. steps.Done.Reverse()], [.. steps.DoneAt.Reverse()], steps.UndoAt))], isNewestFirst: true).Reverse();
    private IEnumerable<(string Name, DateTime At)> UndoneInRow() => InRow([.. all().Select(static steps => WithTimes(steps.Undone, steps.UndoneAt, steps.RedoAt))], isNewestFirst: false);

    /// <param name="next">The time of the first, where the others have none.</param>
    private static Queue<(string Name, DateTime At)> WithTimes(IReadOnlyList<string> names, IReadOnlyList<DateTime> times, DateTime? next) =>
        new(names.Select((name, index) => (name, index < times.Count ? times[index] : index == 0 ? next ?? default : default)));

    /// <summary>The steps of all as they would be taken one after the other, of those that come next in each always the newest, or the oldest.</summary>
    private static IEnumerable<(string Name, DateTime At)> InRow(IReadOnlyList<Queue<(string Name, DateTime At)>> each, bool isNewestFirst)
    {
        while (each.Where(static steps => steps.Count > 0) is var left && (isNewestFirst ? left.MaxBy(static steps => steps.Peek().At) : left.MinBy(static steps => steps.Peek().At)) is { } next) yield return next.Dequeue();
    }

    public object? StepToUndo => LastDone?.StepToUndo;
    public object? StepToRedo => LastUndone?.StepToRedo;
    public DateTime? UndoAt => LastDone?.UndoAt;
    public DateTime? RedoAt => LastUndone?.RedoAt;
    public bool Undo() => LastDone?.Undo() == true;
    public bool Redo() => LastUndone?.Redo() == true;
}

/// <summary>On a panel with steps of its own that are of no document, as what is done with files: with the panel in front, undo and redo go to these.</summary>
public interface IHasSteps
{
    /// <summary>Null while they go to the document that is worked on, as with any other panel.</summary>
    ISteps? Steps { get; }
}

/// <summary>On a panel that shows a document and changes it, in a tab of the document or beside it as the tree does: with the panel in front, that document
/// is the one worked on, which undo, saving and all commands go to.</summary>
public interface IShowsDocument
{
    /// <summary>Null while it shows none, or something that is of none.</summary>
    IDocument? Document { get; }
}

/// <summary>A panel that shows one document: which one its tab's state says. Its title, its dot for what is not saved and the
/// question before it is closed are the document's.
/// <code>
/// [Panel("view", Several = true, Home = DockHome.Middle, KeyPlace = "view")]
/// public sealed class ViewPanel(IDocuments documents) : DocumentPanel(documents)
/// </code></summary>
public abstract class DocumentPanel(IDocuments documents) : Workbench.Panel, IShowsDocument
{
    protected IDocuments Documents { get; } = documents;
    /// <summary>What it shows; null when its document is closed, or not open yet.</summary>
    public IDocument? Document => Documents.Open.FirstOrDefault(document => document.Path == Tab.State);
    public override string? Title => Document?.Title;
    public override bool IsChanged => Document?.IsChanged ?? false;

    /// <summary>The ways back and forth again, which stand first in the bar of a page.</summary>
    protected void DrawSteps(PanelUi ui)
    {
        foreach (var id in (ReadOnlySpan<string>)["fluxion.documents.undo", "fluxion.documents.redo"])
            if (Shell.Commands.Find(id) is { } command && ui.Tool(id, command.Icon, enabled: Shell.Commands.StateOf(command).HasFlag(CommandState.CanRun), tip: Shell.TipOf(command))) Shell.Commands.Run(id);
    }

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
public interface ISceneDocument : IDocument, IThingOwner
{
    new string Path { get; }

    /// <summary>The text. It is read freely, and changed through <see cref="Edit"/> alone, so that the world follows.</summary>
    SceneFile File { get; }
    /// <summary>The files the scene names are still being read: the text is there, and the world is empty until
    /// <see cref="SceneChanged"/> says that it was loaded.</summary>
    bool IsLoading => Loading is not null;
    /// <summary>What is seen. It is another object after the scene was loaded again: ask for it each time.</summary>
    GameWorld World { get; }
    ISelection Selection { get; }

    /// <summary>What it is seen in that is not its own; null, as it starts, where it stands alone. It is made over many frames, and seen when all of it is there.</summary>
    Surroundings? Surroundings { get => null; set { } }
    /// <summary>What is in <see cref="World"/> and not of the scene: the things of its <see cref="Surroundings"/>, for which <see cref="Of"/> has no answer. It is another object
    /// each time that they are others.</summary>
    IReadOnlySet<EntityId> Around => System.Collections.Frozen.FrozenSet<EntityId>.Empty;
    /// <summary>It is seen in something else from now on.</summary>
    event Action? SurroundingsChanged { add { } remove { } }

    /// <summary>Has it be seen posed until what is given is let go of. One can do so at a time.</summary>
    /// <returns>Null where another one poses it, or its world is not there yet.</returns>
    IDisposable? PoseWith(IScenePoser poser) => null;
    /// <summary>The pose is another, as the time moved on: it is laid over the world once somebody asks for that, however often this is said before.</summary>
    void PoseAgain() { }
    /// <summary>Whether something of it is seen otherwise than its text says.</summary>
    bool IsPosed => false;
    /// <summary>Has the world be as the text says while something is read out of it that is to be written into a text.</summary>
    T AtRest<T>(Func<T> read) => read();
    /// <summary>Has the world be as it was seen last while something is read out of it, though a pose is another by now: for what a field was before the change that is just being made, which else
    /// would have the pose be laid anew for each of a thousand things.</summary>
    T AsLastSeen<T>(Func<T> read) => read();

    /// <summary>Has what is changed in it from now on be given to somebody else, until what is given here is let go of. One can do so at a time.</summary>
    /// <returns>Null where another one is given it, while the scene is still being opened, and in the midst of a change.</returns>
    IDisposable? TakeEdits(ISceneEditTaker taker) => null;
    /// <summary>Whether what is changed in it goes to somebody else.</summary>
    bool IsTaken => false;

    /// <summary>It is posed otherwise, or no more, or what is changed in it goes elsewhere: with its text as it was it looks otherwise, or other things can be changed in it.</summary>
    event Action? Posed { add { } remove { } }
    /// <summary>What is wrong in the scene, each at its entity.</summary>
    IReadOnlyList<SceneProblem> Problems { get; }

    /// <summary>Things with all that hangs from them, as the clipboard holds them (<see cref="SceneActions.EntitiesOf"/>). What is inside an instance is
    /// written as things of a scene's own, with all it has here.</summary>
    /// <param name="topmost">None may hang from another of them, see <see cref="Selections.Topmost"/>.</param>
    string Copy(IReadOnlyList<Guid> topmost) => SceneActions.Copy(SceneActions.TextsOf(File, topmost));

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

    /// <summary>What the scene's text itself says is in <see cref="File"/>.</summary>
    SceneEntity? IThingOwner.TextOf(Guid thing) => File.Find(thing);

    /// <summary>What a scene says of an instance and of what is inside one goes by the scripts' types: their places are those of another file.</summary>
    bool IThingOwner.HasScriptPlaces(Guid thing) => File.Find(thing) is { Instance: null };

    /// <summary>The instance a thing is inside of, the outermost, which the scene's text has; null for what the text has itself.</summary>
    Guid? InstanceAround(Guid thing) => null;

    /// <summary>Whether other scenes have instances of this one, which then is one thing that all the rest hangs from.</summary>
    bool IsPrefab => false;

    /// <summary>What a new thing hangs from where nobody says: in a scene that others have instances of the one thing that all hangs from. Null for none.</summary>
    Guid? Root => IsPrefab && SceneActions.RootsOf(File).ToArray() is [var only] ? only : null;

    /// <summary>The files a thing comes from, that of the outermost instance first; none for what only the scene has.</summary>
    IReadOnlyList<InstanceSource> SourcesOf(Guid thing) => [];

    /// <summary>What a thing is called in one of the files it comes from, when that is opened by itself. Null for a thing that is not from it,
    /// and in a model, where things have no UUIDs.</summary>
    Guid? CalledIn(InstanceSource source, Guid thing) => null;

    /// <summary>The path a difference has in one of the files its thing comes from. Null where it cannot be written there: a scene between the
    /// two says it otherwise, or adds what it is in, so that it would not be seen here, or it is where that file's first thing stands and what it is called, which
    /// each scene says itself that has it.</summary>
    string? PathIn(InstanceSource source, InstanceDifference difference) => null;

    /// <summary>What the scene has otherwise in a thing than its file; for an instance also in all that is inside it. Where the instance stands
    /// and what it is called is its own and no difference.</summary>
    IReadOnlyList<InstanceDifference> DifferencesOf(Guid thing) => [];

    /// <summary>What the scene has an instance be without; it can be brought back with <see cref="ISceneEdit.PutBack"/>.</summary>
    IReadOnlyList<TakenOut> TakenOutOf(Guid instance) => [];

    /// <summary>A step was done, undone or redone, or an open edit has moved something: what is in it, so that only what shows
    /// one of these is made anew.</summary>
    event Action<SceneChange>? SceneChanged;

    /// <summary>Things are about to be called otherwise, to hang elsewhere, to come or to go, and can be asked as they are for the last time: for who keeps names of theirs in a file of its own. It is
    /// told with the things whose children it is about, <see cref="Guid.Empty"/> for those that hang from nothing, and with null where it may be all, as when another program wrote the file. Of a step
    /// that is taken back or done again it is not told, as what was done because of it is taken back with it (<see cref="JoinedSteps"/>).</summary>
    event Action<IReadOnlyCollection<Guid>?>? Reshaping { add { } remove { } }

    /// <summary>A change that <see cref="Reshaping"/> told of is about to be a step, and the world is as it will be: what is changed by its edit now is of the same step.</summary>
    event Action<ReshapedScene>? Reshaped { add { } remove { } }

    /// <summary>The entity in the world; one that is not alive where there is none, as while its instance's file is missing.</summary>
    Entity InWorld(Guid entity);

    /// <summary>The UUID of an entity of the world. One inside an instance has one too, though the scene's text has it not.</summary>
    Guid? Of(EntityId entity);
}

/// <summary>A change of a scene that is about to be a step.</summary>
/// <param name="Edit">It can still be gone on with. It is not to be ended.</param>
/// <param name="CalledNow">For each time that things were copied, added, taken into a file or put in the place of others: what one is called now, by what the one was called that it is of. What stands
/// in a file of these can so be said of those. Null for one that it is not about.</param>
/// <param name="Added">The same as names alone, for what is in no instance: all that was put in, by what each is of.</param>
public sealed record ReshapedScene(ISceneEdit Edit, IReadOnlyList<Func<Guid, Guid?>> CalledNow, IReadOnlyList<IReadOnlyDictionary<Guid, Guid>> Added);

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
    /// <summary>Copies things with all that hangs from them, each behind what it is of, as <see cref="SceneEdit.Copy"/> does: quick for thousands. The copy
    /// of a thing inside an instance is the scene's own, and hangs from the same part of the instance.</summary>
    /// <returns>The copies of those that hang from no other of them.</returns>
    IReadOnlyList<(Guid Of, Guid Copy)> Copy(IReadOnlyCollection<Guid> things) => throw new NotSupportedException();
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

    /// <summary>Has all that the scene says of a part which its instance has no more (<see cref="DifferenceKind.Stray"/>) be said of another part of that instance.</summary>
    void PointAt(Guid stray, Guid part) => throw new NotSupportedException();

    /// <summary>Takes a thing with all that hangs from it out into a file of its own, and has an instance of that file stand in its place, with the UUID
    /// the thing had. In the file all keep theirs, and what the scene says of them follows to what they are called in the instance. Where one of them names
    /// something else of the scene, the file has nothing, and that is what differs in this instance. Of an instance it makes a variant.</summary>
    /// <param name="source">What the scene names the file by, <c>uid://…</c>. It has to be there with this text when the edit ends.</param>
    /// <param name="staysHere">Paths of what the thing has for where it stands (<see cref="PlaceParts.Standing"/>): the scene keeps that.</param>
    /// <returns>The text of the file; nothing for what is no thing of the scene itself.</returns>
    byte[] IntoFile(Guid thing, string source, IReadOnlyList<string> staysHere) => throw new NotSupportedException();

    /// <summary>Has instances be things of the scene, with the UUIDs their parts have here and all that differs in them. They follow their file no longer.
    /// One whose file, or that of its first thing, cannot be read stays an instance, as nobody knows what it is made of.</summary>
    /// <param name="all">The instances inside of them too, which stay instances else.</param>
    /// <returns>Those that stay for that reason.</returns>
    IReadOnlyList<Guid> Unpack(IReadOnlyCollection<Guid> instances, bool all = false) => throw new NotSupportedException();

    /// <summary>Has instances be ones of another file. What differs in them stays with the part that is the same there, or else has the same names above it. One
    /// for which the other file has no part is kept, and is among the problems; a value of a component that the other part has not goes.</summary>
    /// <param name="source">As the scene names files: <c>uid://…</c>.</param>
    Swapped Swap(IReadOnlyCollection<Guid> instances, string source) => throw new NotSupportedException();

    /// <returns>Null when nothing was changed, or when the edit was refused, as one that would have a scene stand in itself: then nothing of it is
    /// done, <see cref="Add"/> gives nothing, and the person was told why.</returns>
    new SceneStep? Commit();
    void IFieldEdit.Commit() => Commit();
}

/// <summary>A value that differed in an instance and is gone.</summary>
/// <param name="Thing">The names that lead to what had it in the instance: <c>Arm/Lamp</c>; empty for the instance itself.</param>
/// <param name="Path">As that of an <see cref="InstanceDifference"/>.</param>
public readonly record struct LostValue(string Thing, string Path);

/// <summary>What became of what instances had, as they were made ones of another file.</summary>
/// <param name="Rehung">Things of the scene that hung from a part the other file has not. They hang from the instance itself now.</param>
/// <param name="Gone">What differed and has nothing to stand on any more.</param>
public readonly record struct Swapped(IReadOnlyList<Guid> Rehung, IReadOnlyList<LostValue> Gone);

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

/// <summary>What a step or a moment of an open edit touched.</summary>
/// <param name="Entities">Those whose own text is another.</param>
/// <param name="TreeChanged">Entities came, went, moved or were renamed.</param>
/// <param name="LoadedAgain">Everything may be another: the file was read again.</param>
/// <param name="IsOpen">The edit goes on, as while something is dragged.</param>
public sealed record SceneChange(IReadOnlyCollection<Guid> Entities, bool TreeChanged, bool LoadedAgain, bool IsOpen)
{
    /// <summary>What a finished step was: a change, or one taken back or made again. Null while an edit is open, and where the file was read again.</summary>
    public SceneStepKind? Kind { get; init; }
}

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
    }

    /// <summary>The picked things that hang from no other picked one, those inside of instances too: what is moved, copied or deleted, as the others
    /// go along.</summary>
    public static IReadOnlyList<Guid> Topmost(this ISceneDocument scene)
    {
        var picked = scene.Selection;
        return picked.Entities.Count < 2 ? picked.Entities : [.. picked.Entities.Where(thing => !HangsFromOne(thing))];

        bool HangsFromOne(Guid thing)
        {
            // Counted, as a broken file may hang things in a circle.
            var steps = 0;
            for (var above = scene.Above(thing); above is { } holder && steps <= scene.File.Entities.Count; above = scene.Above(holder))
            {
                if (picked.Contains(holder)) return true;
                if (scene.File.Find(holder) is not null) steps++;
            }
            return false;
        }
    }
}

/// <summary>Work on documents of whatever kind that was not saved when the editor ended without being closed. Service.</summary>
public interface ILostWork
{
    /// <param name="ownFolder">A project's <see cref="IProject.OwnFolder"/>, which need not be the open one's.</param>
    /// <returns>What can be given back there, the newest first.</returns>
    IReadOnlyList<KeptWork> In(string ownFolder);

    /// <summary>Opens a document of the open project with that work done in it, not saved yet.</summary>
    /// <param name="withoutLast">Without its last step, should that be what ended the editor.</param>
    /// <returns>Null where it could not be given back; the person is told why.</returns>
    Task<IDocument?> RestoreAsync(KeptWork work, bool withoutLast);

    /// <summary>The document stays as it is saved. The work is put aside and asked about no more.</summary>
    void PutAside(KeptWork work);

    /// <summary>Has what was changed since a time be given back without a question, as after a program ended by itself and this one goes on for it. To be said before
    /// the project is opened.</summary>
    void GiveBackSince(DateTime time) { }
}
