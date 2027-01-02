// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;
using Fluxion.Workbench;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>How the game of a project stands to a plugin of the engine.</summary>
public enum PluginUse
{
    /// <summary>The game does without it.</summary>
    None,
    /// <summary>It is on from the game's start.</summary>
    FromStart,
    /// <summary>It is built into the game and off as that starts: the game's own code turns it on, as one for a headset that is asked for.</summary>
    LaterOn,
    /// <summary>The project turns it on, but it is not built into the game, which ends at its start.</summary>
    NotBuiltIn,
}

/// <summary>The project that is open. Service.</summary>
public interface IProject
{
    bool IsOpen { get; }
    /// <summary>The folder with <c>project.fluxion</c> in it, whole; empty while none is open.</summary>
    string Folder { get; }
    /// <summary>Its settings and plugins, to be read.</summary>
    ProjectFile File { get; }
    /// <summary>Where the editor keeps what is its own for this project and this computer, outside of the project.</summary>
    string OwnFolder { get; }

    /// <summary>Opens a project in place of this one, after asking what to do with what is not saved.</summary>
    /// <returns>False where the person thought better of it, or it is no project, which they are told. It is done at once where
    /// there is nothing to ask.</returns>
    Task<bool> Open(string folder);
    /// <summary>Closes it and goes back to the start page, after the same question.</summary>
    Task<bool> Close();

    /// <summary>Whether its game has a plugin of the engine. One whose file names none is from before they were named, and has all.</summary>
    /// <param name="plugin">Its id, <c>Renderer3D</c>.</param>
    bool Has(string plugin) => IsOpen && (!File.NamesPlugins || File.EnabledPlugins.Contains(plugin));

    /// <summary>How its game stands to a plugin of the engine.</summary>
    /// <param name="plugin">Its id, <c>Renderer3D</c>.</param>
    PluginUse UseOf(string plugin) => Has(plugin) ? PluginUse.FromStart : PluginUse.None;

    /// <summary>Whether its game has a plugin of the engine, or can have it at once: one that began with nothing takes what is first used.</summary>
    /// <param name="plugin">Its id, <c>Renderer3D</c>.</param>
    bool Offers(string plugin) => !IsOpen || File.EnabledPlugins is { Count: 0 } || UseOf(plugin) != PluginUse.None;

    /// <summary>Has the game use a plugin of the engine, with those that it needs: they are written into the project's files, which the
    /// person is told and can take back. It is done at once where the game has it, or turns it on itself.</summary>
    /// <returns>False where it could not be, which the person was told.</returns>
    Task<bool> TurnOn(string plugin) => Task.FromResult(Has(plugin));

    /// <summary>Takes a plugin from the game, one of the engine or of the project's own, after asking where others need it, which go too. It can be taken back.</summary>
    /// <returns>False where the game still has it.</returns>
    Task<bool> TurnOff(string plugin) => Task.FromResult(!Has(plugin));

    /// <summary>The plugin of the engine that a component or a script of the engine is of, where the game does not have it: it is turned on before the first
    /// one is added.</summary>
    /// <param name="part">What a scene names it by.</param>
    string? LacksFor(string part) => null;

    /// <summary>The game has other plugins of the engine now.</summary>
    event Action? PluginsChanged { add { } remove { } }

    /// <summary>Another one was opened, or none is.</summary>
    event Action? Changed;
}

/// <summary>Projects that were made with an older engine than this editor's. Service.</summary>
public interface IUpgrades
{
    /// <summary>The number of the engine that a project names, where it is older; null for all others. The project's files are read for it, so not on the window's thread.</summary>
    /// <param name="folder">The project's.</param>
    string? OlderEngineOf(string folder);

    /// <summary>Opens the page that lists what would be changed in it, and changes it where the person wants that.</summary>
    void Show(string folder);
}

/// <summary>Whether the code of the open project may run on this computer: a project from somebody else can do what its author wants as
/// soon as it is compiled. A person is asked once for each folder, and the answer is kept with their own settings. Service.</summary>
public interface ITrust
{
    /// <summary>Whether it was said that the open project may; nobody is asked by this.</summary>
    bool IsTrusted { get; }

    /// <summary>Asks the person where they were not asked yet; all who ask meanwhile share one question. One who said no is asked again,
    /// so ask only where they just wanted something that needs it, or at the opening of the project.</summary>
    Task<bool> Ask();

    /// <summary>Trusts a folder without a question, as a project the editor just made.</summary>
    /// <param name="keep">Whether also from now on, and not only while the program runs.</param>
    void Trust(string folder, bool keep = true);

    event Action? Changed;
}

/// <summary>How far the description of the code is.</summary>
public enum CodeState
{
    /// <summary>There is no code, or nobody began.</summary>
    None,
    /// <summary>The person did not say that the project's code may run (<see cref="ITrust"/>).</summary>
    NotTrusted,
    /// <summary>It is being compiled and described. <see cref="ICode.Description"/> is the last good one meanwhile.</summary>
    Working,
    Ready,
    /// <summary>It does not compile, or could not be described: <see cref="IProblems"/> has why. The last good description stays.</summary>
    Failed,
}

/// <summary>What the code may call otherwise now: a component or a script, or a field of one.</summary>
/// <param name="Part">The part's name: the one it had where <paramref name="Field"/> is null, else the one it has.</param>
/// <param name="Field">The key the field had; null where the part itself has another name.</param>
/// <param name="Now">The name or key that it seems to have now.</param>
public sealed record CodeRename(string Part, string? Field, string Now, bool IsScript);

/// <summary>What the project's code has: its components and scripts with their fields, without any of it being loaded. Service.</summary>
public interface ICode
{
    /// <summary>The last good description; null before there is one.</summary>
    CodeDescription? Description { get; }
    /// <summary>The description has what the game's own code brings, or there is no such code. Before that it has only what the engine brings, and a
    /// script it does not have is not a fault yet.</summary>
    bool KnowsTheGame => Description is not null;
    /// <summary>What the engine brings with all of its plugins, whether the game has them on or not; null before it is known.</summary>
    CodeDescription? OfEngine => null;
    /// <summary>It is being compiled and described just now.</summary>
    bool IsWorking { get; }
    CodeState State => IsWorking ? CodeState.Working : Description is null ? CodeState.None : CodeState.Ready;
    /// <summary>Where in the project's code a component or script is written, or a field of it; null where that is not known, as for what
    /// is from an engine's plugin.</summary>
    /// <param name="field">The field's name in code.</param>
    TextPlace? PlaceOf(string part, string? field = null) => null;
    /// <summary>The same for a place that a description tells, as that of a field within another.</summary>
    TextPlace? PlaceOf(CodePlace place) => null;
    /// <summary>A component or script by the name a scene gives it, by a former name too, or a script that a plugin describes by what it goes by (<see cref="NameOf"/>);
    /// null where the code has none.</summary>
    PartDescription? Find(string part);
    /// <summary>The scripts that plugins describe one by one, which <see cref="Description"/> has not; null where nobody asks for them.</summary>
    PartDescribers? Described => null;
    /// <summary>What a script of a thing goes by, which <see cref="Find"/> takes: its type, or what says which one it is where a plugin describes scripts of the type one by one
    /// (<see cref="IPartDescriber"/>).</summary>
    /// <param name="jsonOf">What the script has at a key.</param>
    string NameOf(string type, Func<string, string?> jsonOf) => Described?.NameOf(type, jsonOf) ?? type;
    /// <summary>The errors and warnings of the code as it was saved last.</summary>
    IReadOnlyList<CodeProblem> Problems => Description?.Problems ?? [];
    /// <summary>Done when the code as it is saved now is known, or found to be wrong: how it is then. To be awaited before something needs
    /// the code, as the game that is about to be played.</summary>
    Task<CodeState> Settled(CancellationToken stop) => Task.FromResult(State);
    /// <summary>The game's program as it is made of the code as it is saved now, a <c>.dll</c> that can be started as it is; null where whoever wants
    /// to play has to build it.</summary>
    Task<string?> ProgramAsync(CancellationToken stop) => Task.FromResult<string?>(null);
    /// <summary>The assemblies of the game's own projects of the code as it is saved now, for a game that runs to go on in. Null where the code has an
    /// error, and where only a build of the project itself makes them whole.</summary>
    Task<GameAssemblies?> AssembliesAsync(CancellationToken stop) => Task.FromResult<GameAssemblies?>(null);
    /// <summary>Those that scenes still name and the code has no more, each with the one new name it may have now. A person answers for
    /// each with <see cref="Answer"/>.</summary>
    IReadOnlyList<CodeRename> Renames => [];
    /// <summary>Says whether it is the same under another name; if so all scenes are given the new one.</summary>
    void Answer(CodeRename rename, bool isSo) { }
    event Action? Changed;
}

/// <summary>A file of the project that others can point at, or a part of one, as a mesh in a model.</summary>
/// <param name="Kind">What it is, by the name of its kind: <c>picture</c>, <c>model</c>, <c>scene</c>.</param>
/// <param name="Path">From the project's folder, with <c>/</c>.</param>
/// <param name="Part">Its name inside its file; null for the file itself.</param>
public sealed record AssetEntry(AssetId Id, string Kind, string Path, string? Part = null)
{
    public string Name => Part ?? System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>Several files that are dragged together, as from the panel of the files into a view; one alone is carried as its <see cref="AssetEntry"/>.</summary>
public sealed record DraggedAssets(IReadOnlyList<AssetEntry> Assets);

public static class AssetDrops
{
    /// <summary>The files that are carried, however many they are; none where it is something else.</summary>
    public static IReadOnlyList<AssetEntry> In(object? payload) => payload switch { AssetEntry one => [one], DraggedAssets several => several.Assets, _ => [] };

    /// <summary>Takes the files that are dropped on what was just drawn, be they carried within the window or dropped from outside: those are copied into
    /// the project first.</summary>
    /// <param name="files">Null where none come from outside.</param>
    /// <param name="fits">Which of them are taken.</param>
    /// <param name="take">Gets those that fit. For files from outside it is called later, when what was there may be gone.</param>
    public static void TakesAssets(this PanelUi ui, Shell shell, string id, IFiles? files, Func<AssetEntry, bool> fits, Action<IReadOnlyList<AssetEntry>> take)
    {
        if (ui.Drag.Payload is null || !ui.IsPointedAt(id)) return;
        if (files is not null && ui.Drops<FilesDropped>(id, out var outside)) _ = CopyAndTake(shell, files, outside.Files, fits, take);
        else if (In(ui.Drag.Payload).Where(fits).ToArray() is { Length: > 0 } taken && ui.Drops<object>(id, out _)) take(taken);
    }

    /// <summary>The same for what takes one file alone, as a field. Who drops several is told why none is taken.</summary>
    public static void TakesAsset(this PanelUi ui, Shell shell, string id, IFiles? files, Func<AssetEntry, bool> fits, Action<AssetEntry> take)
    {
        if (ui.Drag.Payload is DraggedAssets or FilesDropped { Files.Count: > 1 })
        {
            if (ui.Drops<object>(id, out _)) shell.Notify(shell.Words["fluxion.shell.one-file"]);
        }
        else ui.TakesAssets(shell, id, files, fits, taken => take(taken[0]));
    }

    private static async Task CopyAndTake(Shell shell, IFiles files, IReadOnlyList<string> outside, Func<AssetEntry, bool> fits, Action<IReadOnlyList<AssetEntry>> take)
    {
        var came = await files.CopyIn(outside);
        if (came.Where(fits).ToArray() is { Length: > 0 } taken) take(taken);
        else if (came.Count > 0) shell.Notify(shell.Words.Say("fluxion.shell.not-here", ("name", string.Join(", ", came.Select(static asset => asset.Name)))));
    }
}

/// <summary>How a file names an asset.</summary>
public enum AssetUseKind
{
    /// <summary>By its UUID in a scene, a prefab or settings.</summary>
    Link,
    /// <summary>By its path, as a font of a page or a style.</summary>
    Path,
    /// <summary>In the project's code.</summary>
    Code,
    /// <summary>A scene has an instance of it.</summary>
    Instance,
}

/// <summary>A place where an asset is named.</summary>
/// <param name="File">The file that names it, from the project's folder.</param>
/// <param name="Asset">What it names.</param>
/// <param name="Line">Counted from 1; 0 where it is not known.</param>
public readonly record struct AssetUse(string File, AssetId Asset, AssetUseKind Kind, int Line = 0);

/// <summary>The project's files by their UUIDs. Service.</summary>
public interface IAssets
{
    AssetDatabase Database { get; }
    /// <summary>Done when the files' ids are known, be it from the last time the project was open: until then whoever asks the
    /// <see cref="Database"/> has it look through the whole project, for which the window's thread is not to wait.</summary>
    Task Known => Task.CompletedTask;
    IReadOnlyList<AssetEntry> All { get; }
    /// <summary>All files, also those that nobody gave an id yet, as one that was copied into the folder by hand.</summary>
    IReadOnlyList<AssetEntry> Files => All;
    /// <summary>The files are gone through for the first time, and one that is not found may be there.</summary>
    bool IsReading => false;
    /// <summary>The icon of a file: that of its kind, but for a scene that others are made of, which has the icon of an instance; null for one of no
    /// kind.</summary>
    /// <param name="path">From the project's folder, or whole.</param>
    string? IconOf(string path) => null;
    AssetEntry? Find(AssetId id);
    AssetEntry? Find(string path);

    /// <summary>Whether a field that wants this type takes that asset.</summary>
    /// <param name="type">A field's <see cref="FieldDescription.Of"/>, or the names of kinds with a space between each.</param>
    bool Fits(AssetEntry asset, string type);

    /// <summary>Whether a field takes that asset: its type does, and the file has one of the endings the field asks for
    /// (<see cref="FieldHints.AssetFilter"/>).</summary>
    bool Fits(AssetEntry asset, FieldDescription field) => (field.Of is not { } type || Fits(asset, type)) && FieldHints.HasEnding(asset.Path, FieldHints.AssetFilter(field));

    /// <summary>The assets a file names.</summary>
    IReadOnlyList<AssetUse> Uses(AssetId id) => [];
    /// <summary>Where an asset is named, for it to be told before it is deleted. They are looked for beside the window, and
    /// <see cref="Changed"/> is raised when more are known.</summary>
    IReadOnlyList<AssetUse> UsedBy(AssetId id) => [];
    /// <summary>Whether all that name an asset are known by now, so that <see cref="UsedBy"/> leaves none of them out.</summary>
    bool KnowsUses => true;

    /// <summary>A small picture of it. One that is not made yet is <see cref="PictureId.IsNone"/>, and <see cref="Changed"/> is
    /// raised when it is.</summary>
    PictureId PictureOf(AssetId id);

    /// <summary>Files came, went or have other contents: which, or null where it may be all. It is none of them where only some without an id did.</summary>
    event Action<IReadOnlyCollection<AssetId>?>? Changed;

    /// <summary>Raised before <see cref="Changed"/> for files without an id, which that cannot name: their paths from the project's folder.</summary>
    event Action<IReadOnlyCollection<string>>? NamelessChanged { add { } remove { } }

    /// <summary>Files are on the disk with other contents, or are brought in in another way, or are there now or at another place: their paths from the project's
    /// folder. For who has them read again, as a running game does; of those that went it is not told.</summary>
    event Action<IReadOnlyCollection<string>>? Written { add { } remove { } }

    /// <summary>The engine knows by now of files that came, went or moved: their whole paths, as they were and as they are.</summary>
    event Action<IReadOnlyCollection<string>>? EngineKnows { add { } remove { } }
}

/// <summary>What the attributes of a field in code ask of the row that shows it, beside its shape.</summary>
public static class FieldHints
{
    /// <summary>The endings of files a field takes, with a comma between each: <c>png,jpg</c>; null where it takes all.</summary>
    public static string? AssetFilter(FieldDescription field) => field.Hints?.GetValueOrDefault("assetFilter")?.ToString();

    /// <summary>Whether a file has one of the endings, with or without their points.</summary>
    public static bool HasEnding(string path, string? endings) => string.IsNullOrWhiteSpace(endings)
        || endings.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Any(ending => path.EndsWith("." + ending.TrimStart('*', '.'), StringComparison.OrdinalIgnoreCase));
}

/// <summary>The panel of the project's files. Service.</summary>
public interface IFiles
{
    /// <summary>The folder that is shown, from the project's, with <c>/</c>; empty for the project itself. New files go there.</summary>
    string Folder { get; }
    /// <summary>The files and folders that are picked there, from the project's folder.</summary>
    IReadOnlyList<string> Picked { get; }

    /// <summary>Goes to a file and picks it, and brings the panel to the front.</summary>
    void Show(string path);
    /// <summary>Picks files and folders of the shown folder, as a panel does in which they are clicked on; none for an empty list.</summary>
    /// <param name="folder">The folder to show; the one that is shown where it is left out.</param>
    void Pick(IReadOnlyList<string> paths, string? folder = null) { }
    /// <summary>Has Windows show a folder in its own window, or a file picked in the one it is in.</summary>
    /// <param name="path">Whole, and anywhere on the computer.</param>
    void ShowInWindows(string path) { }

    /// <summary>Copies files and folders from anywhere on the computer into the project. A name that is taken gets a number.</summary>
    /// <param name="folder">Where they go, from the project's folder. Where it is left out they go to the shown one, and what is in the project already
    /// stays where it is.</param>
    /// <returns>The assets that came of them. What cannot be copied is told to the person and is not among them.</returns>
    Task<IReadOnlyList<AssetEntry>> CopyIn(IReadOnlyList<string> files, string? folder = null);

    /// <summary>Has a new file written, which goes again when that is taken back among the files, or with the step of a document that it was made for.</summary>
    /// <param name="stepName">What the person did.</param>
    /// <param name="path">The file, whole.</param>
    /// <param name="write">Writes it, beside the window.</param>
    /// <param name="isAlone">No document has a step with it: the making is a step of the files.</param>
    /// <returns>Null where it could not be, which the person was told; else what is to be asked right after the document has its step.</returns>
    async Task<Action<IDocument>?> Make(string stepName, string path, Action write, bool isAlone = false)
    {
        await Task.Run(write);
        return _ => { };
    }

    /// <summary>Asks for a name and makes a new file of it in the folder that is shown, as a step of the files, and picks it.</summary>
    /// <param name="title">What the person is asked: "New scene".</param>
    /// <param name="ending">With its point.</param>
    /// <param name="write">Gives what the file of that name begins with, beside the window.</param>
    /// <param name="name">The one that is offered.</param>
    /// <returns>The file, whole; null where none was made, as the person thought better of it.</returns>
    Task<string?> MakeNew(string title, string ending, Func<string, byte[]> write, string name = "") => Task.FromResult<string?>(null);

    /// <summary>The same for a row of <see cref="NewFileAttribute"/>, whose text it begins with.</summary>
    /// <param name="from">The file it is made of, for a row that is for that.</param>
    Task<string?> MakeNew(PluginRow row, string name = "", AssetEntry? from = null) => Task.FromResult<string?>(null);

    /// <summary>Asks for a name that no file has yet in the folder that is shown, for one that is made with <see cref="Make"/>.</summary>
    /// <param name="name">The one that is offered, with a number behind it where it is taken. What no file can have in its name is left out of it.</param>
    /// <returns>Where the file is to be, whole; null where the person thought better of it.</returns>
    Task<string?> AskNew(string title, string ending, string name = "") => Task.FromResult<string?>(null);

    /// <summary>Something else is picked, or another folder is shown.</summary>
    event Action? Changed;
}

/// <summary>On any class of the plugin, or on a card: something a new project can begin as.
/// <code>[Starter("racing", "starters/racing", Title = "Racing", Group = "3D")]</code></summary>
/// <param name="folder">A folder beside the card as those of the engine: its files, with <c>template.xml</c>, and <c>template.png</c> as its picture. What it is about
/// is said there too, or in the words of the plugin by the id of the row with <c>.tip</c> behind it.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class StarterAttribute(string id, string folder) : RowAttribute(id)
{
    public string Folder { get; } = folder;
    /// <summary>Those of a group stand together among all starters.</summary>
    public string? Group { get; set; }
}

/// <summary>Makes new projects with the engine's tool. Service.</summary>
public interface IProjectMaker
{
    /// <summary>The folder that new projects go into.</summary>
    string Place { get; }

    /// <summary>Makes a project and opens it. The person is told where it cannot be.</summary>
    /// <param name="template">A folder with what it is made of, as that of a <see cref="StarterAttribute"/>.</param>
    /// <param name="folder">Where it goes, with nothing in it so far.</param>
    /// <returns>Whether it is open.</returns>
    Task<bool> Make(string template, string name, string folder);
}

/// <summary>On any class of the plugin, or on a card: a kind of file that can be made new, from a text beside the card.
/// <code>[NewFile("script", "templates/Script.cs.txt", Icon = "Code", Folder = "Game")]</code></summary>
/// <param name="file">The text it begins with, a path beside the card. <c>{{Name}}</c> and <c>{{Namespace}}</c> are put in.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class NewFileAttribute(string id, string file) : RowAttribute(id)
{
    public string File { get; } = file;
    /// <summary>The folder it is made in, from the project's; the one that is shown where it is left out.</summary>
    public string? Folder { get; set; }
    /// <summary>The ending of what is made, with its point; that of the text without <c>.txt</c> where it is left out.</summary>
    public string? Ending { get; set; }
    /// <summary>What it makes is a script of the file's name in the game's own namespace: it is offered too where scripts are put on things.</summary>
    public bool MakesScript { get; set; }
    /// <summary>What it makes is a script that an <see cref="IPartDescriber"/> knows, of this type: it is offered too where scripts are put on things.</summary>
    public string? Part { get; set; }
    /// <summary>The id of the <see cref="Workbench.MenuAttribute"/> it stands in; the menu of the files itself where it is left out.</summary>
    public string? Menu { get; set; }
    /// <summary>The engine's plugins that read such files: the kind is not offered in a project that has them not. See <see cref="RowNeeds"/>.</summary>
    public string? Needs { get; set; }
    /// <summary>The endings of the files that such a one is made of, with a space between each, as a material of a shader: <c>{{Asset}}</c> in the text is then
    /// that file's id, and it is offered for such a file alone, and where one is dropped that has no place there itself.</summary>
    public string? From { get; set; }
}

/// <summary>What a row's <c>Needs</c> asks of the open project: the engine's plugins that it does nothing without, with a space between those that it needs all and a
/// <c>|</c> between those of which one will do, <c>"UI Renderer2D|Renderer3D"</c>.</summary>
public static class RowNeeds
{
    /// <summary>Whether the project has all that the row needs, or can have it at once. Without a project anything goes.</summary>
    public static bool Offers(this IProject? project, PluginRow row) => project is null || Of(row).All(ways => ways.Any(project.Offers));

    /// <summary>Has the game use what the row needs: of several that will do the one it has, or the first.</summary>
    /// <returns>False where it could not be, which the person was told.</returns>
    public static async Task<bool> TurnOnFor(this IProject? project, PluginRow row)
    {
        if (project is not { IsOpen: true }) return true;
        foreach (var ways in Of(row))
            if (!ways.Any(way => project.UseOf(way) is PluginUse.FromStart or PluginUse.LaterOn) && !await project.TurnOn(ways[0])) return false;
        return true;
    }

    private static IEnumerable<string[]> Of(PluginRow row) => (row.Text("needs") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static need => need.Split('|'));
}

/// <summary>Makes files from the texts that rows of <see cref="NewFileAttribute"/> name.</summary>
public static partial class NewFiles
{
    private const string GameProject = "Game/Game.csproj", TextEnding = ".txt";

    [System.Text.RegularExpressions.GeneratedRegex("<RootNamespace>\\s*([^<\\s]+)\\s*</RootNamespace>")]
    private static partial System.Text.RegularExpressions.Regex RootNamespace();

    /// <summary>What a person typed as a name in code: <c>big door</c> is <c>BigDoor</c>; empty where nothing of it can be one.</summary>
    public static string NameInCode(string typed)
    {
        var name = new System.Text.StringBuilder();
        var beginsWord = true;
        foreach (var letter in typed)
        {
            if (!char.IsLetterOrDigit(letter)) beginsWord = true;
            else if (name.Length > 0 || char.IsLetter(letter))
            {
                name.Append(beginsWord ? char.ToUpperInvariant(letter) : letter);
                beginsWord = false;
            }
        }
        return name.ToString();
    }

    /// <summary>What a new script is called by what was typed; empty where nothing of it can be a name. A class has a name that can stand in code, and any other file one that a file can
    /// have, with a capital.</summary>
    /// <param name="row">What makes it: see <see cref="NewFileAttribute.Part"/>.</param>
    public static string NameOf(PluginRow row, string typed) => row.Text("part") is null ? NameInCode(typed)
        : FreeNames.InFiles(typed) is { Length: > 0 } name ? char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..] : "";

    /// <summary>The namespace of the game's own code.</summary>
    public static string NamespaceOf(string projectFolder)
    {
        var project = Path.Combine(projectFolder, GameProject);
        return File.Exists(project) && RootNamespace().Match(File.ReadAllText(project)) is { Success: true } found ? found.Groups[1].Value : "Game";
    }

    /// <summary>Where a new file of a row goes, whole.</summary>
    /// <param name="shownFolder">The folder that is shown, from the project's: it goes there where the row names none, or one that it lies in.</param>
    public static string PathOf(PluginRow row, string projectFolder, string name, string shownFolder = "")
    {
        var file = row.Text("file") ?? "";
        var ending = row.Text("ending") ?? Path.GetExtension(file.EndsWith(TextEnding, StringComparison.OrdinalIgnoreCase) ? file[..^TextEnding.Length] : file);
        var folder = row.Text("folder") is { } own && !(shownFolder + "/").StartsWith(own + "/", StringComparison.OrdinalIgnoreCase) ? own : shownFolder;
        return Path.GetFullPath(Path.Combine(projectFolder, folder, name + ending));
    }

    /// <summary>Writes a new file.</summary>
    /// <param name="text">The file of the row's text, as <see cref="RowFiles.PathOf"/> gives it.</param>
    /// <param name="from">The file it is made of, for a row that is for that.</param>
    /// <exception cref="IOException">There is one already, which stays as it is, or it cannot be written.</exception>
    public static void Write(string text, string path, string name, string projectFolder, AssetId from = default) =>
        Fluxion.SceneText.SceneSaver.SaveNew(System.Text.Encoding.UTF8.GetBytes(TextOf(text, name, projectFolder, from.ToString())), path);

    /// <summary>What a new file would say.</summary>
    /// <param name="from">What the file it is made of is named by.</param>
    public static string TextOf(string text, string name, string projectFolder, string from) =>
        File.ReadAllText(text).Replace("{{Name}}", name).Replace("{{Namespace}}", NamespaceOf(projectFolder)).Replace("{{Asset}}", from);

    /// <summary>Whether a row makes a file of such a one, as a material of a shader.</summary>
    public static bool IsOf(PluginRow row, string path) => row.Text("from")?.Split(' ').Any(ending => path.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) == true;
}

/// <summary>On any class of the plugin, or on a card: a kind of asset.</summary>
/// <param name="endings">The files' endings with a space between each: <c>.png .jpg .webp</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class AssetKindAttribute(string id, string endings) : RowAttribute(id)
{
    public string Endings { get; } = endings;
    /// <summary>The types of fields that take it, with a space between each, by their full names in code.</summary>
    public string? Types { get; set; }
    /// <summary>The name of the theme's colour that it is marked with, beside its icon.</summary>
    public string? Color { get; set; }
    /// <summary>A name that a file ending in <c>.json</c> has near its beginning when it is one of these: other data ends so too.</summary>
    public string? Mark { get; set; }
    /// <summary>The engine's plugin that reads such files: a scene that is made of one does nothing without it.</summary>
    public string? Needs { get; set; }
    /// <summary>The kind that it is listed with, by its own name, as the materials of flat things are with all others.</summary>
    public string? Under { get; set; }
    /// <summary>Its files are text that a person can read: where no page of the editor opens them, the person's own editor for code does.</summary>
    public bool IsText { get; set; }
}

/// <summary>On a class that is an <see cref="IFileOpener"/>: does something else with a file that a person opens than to show it as a document, as a package is
/// installed.
/// <code>[FileOpener("package", ".fxpackage")] public sealed class PackageOpener(PackageShelf shelf) : IFileOpener { … }</code></summary>
/// <param name="endings">The files' endings with a space between each.</param>
public sealed class FileOpenerAttribute(string id, string endings) : RowAttribute(id)
{
    public string Endings { get; } = endings;

    /// <summary>Whether a row is for such a file.</summary>
    public static bool IsFor(PluginRow row, string path) => row.Text("endings")?.Split(' ').Any(ending => path.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) == true;
}

public interface IFileOpener
{
    /// <param name="path">The file, whole.</param>
    void Open(string path);
}

/// <summary>On a class that is an <see cref="IThumbnail"/>: makes the small pictures of a kind of asset.
/// <code>[Thumbnail("material", Endings = ".mat3d .mtlx", IsDrawn = true)]</code></summary>
public sealed class ThumbnailAttribute(string assetKind) : RowAttribute("")
{
    public string AssetKind { get; } = assetKind;
    /// <summary>The endings of the files that it makes them of, with a space between each; all of the kind where it is left out.</summary>
    public string? Endings { get; set; }
    /// <summary>They are drawn with the graphics card, over some of the window's frames and one after the other. Until one is there the file has the picture of
    /// another maker, where there is one that is not drawn, so that something is seen at once.</summary>
    public bool IsDrawn { get; set; }
}

public interface IThumbnail
{
    /// <summary>Its picture as pixels, red, green, blue and alpha with a byte each. It is not called on the window's thread, but for one that is
    /// <see cref="ThumbnailAttribute.IsDrawn"/>, which has to wait between its steps, so that the window goes on.</summary>
    /// <returns>Null where the file has none.</returns>
    Task<(byte[] Pixels, int Width, int Height)?> Make(AssetEntry asset, string file, int size, CancellationToken cancelled);
}

/// <summary>The engine with the open project's plugins and none of its code, which draws with the window's device: what still
/// worlds, resources and renderers of views are made by. Service.</summary>
public interface IEngine
{
    /// <summary>Null while no project is open, or while its plugins cannot be started; the person is told why. It is another one
    /// after another project was opened: let go of all that was made with the old one when <see cref="Leaving"/> is raised.</summary>
    Fluxion.Core.Application.GameApplication? Application { get; }

    /// <summary>Whether it is known already which application there is, so that asking for it takes no time.</summary>
    bool IsReady => true;

    /// <summary>The application too, but where it is not there yet it is made a little each frame, where asking for <see cref="Application"/> would
    /// make it at once.</summary>
    Task<Fluxion.Core.Application.GameApplication?> ReadyAsync() => Task.FromResult(Application);

    /// <summary>The engine's own folder, with its tools and templates; null where it is not on this computer, and then nothing can
    /// be compiled or played.</summary>
    string? Folder { get; }
    /// <summary>Its tool <c>fluxion.dll</c>, which is run by <c>dotnet</c>; null where it is not there.</summary>
    string? Tool { get; }

    /// <summary>The application is about to be disposed, and all worlds, renderers and pictures made with it before it.</summary>
    event Action? Leaving;
    event Action? Changed;
}
