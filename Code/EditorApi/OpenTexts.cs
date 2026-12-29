// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>The files of a kind that are open as texts, each once, for a plugin that has a page for them. They follow the disk, close with the project, and are kept
/// when the plugin goes. The engine is given what is not saved, so that all that is made of a file shows what it says by now.</summary>
/// <remarks>On the window's thread. A plugin derives its service from it, and has its <see cref="IDocumentKind"/> and its <see cref="KeepsTexts"/> ask that.</remarks>
public abstract class OpenTexts<TText, TDocument> : IDisposable where TText : class where TDocument : TextDocument<TText>
{
    private readonly string _kind;
    private readonly IDocuments? _documents;
    private readonly IEngine? _engine;
    private readonly List<TDocument> _open = [];
    /// <summary>What was last told of each, by its path from the project's folder.</summary>
    private readonly Dictionary<string, TText?> _told = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>What the engine was given in place of files on the disk.</summary>
    private readonly Dictionary<string, TText> _given = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _toGive = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Those that say something else since <see cref="Rested"/> was raised for them.</summary>
    private readonly HashSet<string> _resting = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>What the engine does not get as it is, as <see cref="MayGive"/> has it.</summary>
    private readonly HashSet<string> _withheld = new(StringComparer.OrdinalIgnoreCase);
    private GameApplication? _givenTo;
    private long _changedLast;

    /// <param name="kind">The whole id of the documents' <see cref="DocumentKindAttribute"/>.</param>
    protected OpenTexts(string kind, Shell shell, IProject project, IAssets assets, IDocuments? documents, IEngine? engine)
    {
        (_kind, Shell, Project, Assets, _documents, _engine) = (kind, shell, project, assets, documents, engine);
        project.Changed += Leave;
        assets.Changed += FollowDisk;
        if (documents is not null) documents.Changed += LetGoOfClosed;
        if (engine is not null) engine.Changed += GiveAllAgain;
    }

    protected Shell Shell { get; }
    protected IProject Project { get; }
    protected IAssets Assets { get; }
    protected IEngine? Engine => _engine;
    protected bool IsGone { get; private set; }

    // ---- What a kind of texts says of itself

    /// <param name="path">Whole.</param>
    protected abstract TDocument Made(TextHome home, string path, TText? text);
    /// <summary>Reads a file's text, beside the window.</summary>
    protected abstract TText Read(byte[] bytes, string path);
    /// <summary>So long nothing is changed before the engine is given it, and <see cref="Rested"/> is raised. Nought does both with the next frame.</summary>
    protected virtual TimeSpan LeftAlone => TimeSpan.Zero;
    /// <summary>The engine is given a file from when it is opened on, and not only what is not saved: it makes something else of one that is being worked on.</summary>
    protected virtual bool GivesFromTheStart => false;

    // ---- The documents

    /// <summary>What a file says is another, or it was closed; with its path from the project's folder.</summary>
    public event Action<string>? Changed;
    /// <summary>The same once nothing was changed for <see cref="LeftAlone"/>, for who makes something of a file that takes longer: while something is dragged it is not told.
    /// The engine was given the text by then.</summary>
    public event Action<string>? Rested;

    protected IReadOnlyList<TDocument> Open => _open;

    /// <summary>The text that the engine was given of a file, and with it each running game; null where they read the file itself.</summary>
    public TText? GivenOf(string path) => _given.GetValueOrDefault(path);

    /// <summary>The open document of a file, by its path from the project's folder; null for one that is not open here.</summary>
    public TDocument? Of(string path) => _open.Find(document => Inside(document).Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>A document's path from the project's folder.</summary>
    public string Inside(TDocument document) => Path.GetRelativePath(Project.Folder, document.Path).Replace('\\', '/');

    /// <summary>The document of a file, once more where it is open.</summary>
    /// <param name="path">Whole.</param>
    public TDocument Document(string path, TText? text)
    {
        if (_open.Find(document => !document.IsGone && document.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } known) return known;
        var made = Made(new(Project, Shell), path, text);
        _open.Add(made);
        _told[Inside(made)] = made.TextOf(TextDocument<TText>.Own);
        made.Changed += () => Follow(made);
        if (GivesFromTheStart) GiveSoon(Inside(made));
        return made;
    }

    public TDocument Document(string path) => Document(path, Read(File.ReadAllBytes(path), path));
    public async Task<IDocument> DocumentAsync(string path, CancellationToken stop) => Document(path, await Task.Run(() => Read(File.ReadAllBytes(path), path), stop));

    /// <summary>Opens a file on its page.</summary>
    /// <param name="path">From the project's folder.</param>
    public async Task<TDocument?> OpenAsync(string path) => _documents is null ? null : await _documents.OpenFileAsync(Path.GetFullPath(Path.Combine(Project.Folder, path))) as TDocument;

    /// <summary>Gives back what was not saved when the program ended.</summary>
    public async Task<IDocument?> GiveBack(KeptWork work, bool withoutLast)
    {
        var folder = Project.Folder;
        var text = await Task.Run(() => File.Exists(work.Path) ? Read(File.ReadAllBytes(work.Path), work.Path) : null);
        if (!Project.IsOpen || Project.Folder != folder) return null;
        var document = Document(work.Path, text);
        document.TakeKept(work, withoutLast);
        if (_documents?.Open.Contains(document) == false) _documents.Take(_kind, document);
        return document;
    }

    // ---- What is told

    private void Follow(TDocument document)
    {
        var (path, text) = (Inside(document), document.TextOf(TextDocument<TText>.Own));
        if (!_told.TryGetValue(path, out var told) || !document.IsSame(told, text))
        {
            _told[path] = text;
            _resting.Add(path);
            Changed.Tell(path);
        }
        GiveSoon(path);
        LetGoOfMoved();
    }

    private void LetGoOfClosed()
    {
        foreach (var gone in _open.Where(static document => document.IsGone).ToArray())
        {
            _open.Remove(gone);
            LetGoOf(Inside(gone), gone);
        }
    }

    /// <summary>A file of another name is another to the engine.</summary>
    private void LetGoOfMoved()
    {
        foreach (var path in _told.Keys.Where(path => Of(path) is null).ToArray()) LetGoOf(path, null);
    }

    private void LetGoOf(string path, TDocument? closed)
    {
        _told.Remove(path);
        _resting.Add(path);
        Changed.Tell(path);
        _toGive.Add(path);
        GiveNow(closed);
    }

    private void FollowDisk(IReadOnlyCollection<AssetId>? which) => Shell.Post(() =>
    {
        foreach (var document in _open.ToArray())
            if (!document.IsGone) document.FollowDisk();
    });

    // ---- What the engine is given

    private async void GiveSoon(string path)
    {
        if (_given.GetValueOrDefault(path) == Wanted(path) && !_resting.Contains(path)) return;
        _changedLast = Stopwatch.GetTimestamp();
        if (!_toGive.Add(path) || _toGive.Count > 1) return;
        while (LeftAlone - Stopwatch.GetElapsedTime(_changedLast) is { Ticks: > 0 } still) await Task.Delay(still);
        Shell.Post(() => GiveNow(null));
    }

    /// <summary>Whether the engine and the running games may have this text. Where not they go on with the one they have, until <see cref="GiveAgain"/>.</summary>
    protected virtual bool MayGive(string path, TText text) => true;

    /// <summary>What may be given now that could not before, is.</summary>
    protected void GiveAgain(string path)
    {
        if (!_withheld.Remove(path)) return;
        _toGive.Add(path);
        GiveNow(null);
    }

    private TText? Wanted(string path) => Of(path) is { IsGone: false } document && (GivesFromTheStart || document.IsChanged) ? document.TextOf(TextDocument<TText>.Own) : null;

    /// <param name="closed">One whose file is given back to the disk.</param>
    private void GiveNow(TDocument? closed)
    {
        string[] paths = [.. _toGive], rested = [.. _resting];
        _toGive.Clear();
        _resting.Clear();
        GiveEngine(paths, closed);
        foreach (var path in rested) Rested.Tell(path);
    }

    private void GiveEngine(string[] paths, TDocument? closed)
    {
        if (IsGone || _engine is not { IsReady: true, Application: { } application }) return;
        if (application != _givenTo)
        {
            _givenTo = application;
            _given.Clear();
        }
        var others = new List<string>();
        foreach (var path in paths)
        {
            var (wanted, given) = (Wanted(path), _given.GetValueOrDefault(path));
            _withheld.Remove(path);
            if (ReferenceEquals(wanted, given)) continue;
            if (wanted is not null && !MayGive(path, wanted))
            {
                _withheld.Add(path);
                continue;
            }
            var asset = GameFiles.ProjectScheme + path;
            application.Files.Lay(asset, wanted is null ? null : (Of(path)?.ToBytes ?? throw new InvalidOperationException("a text that is given has no bytes"))());
            // What was saved is on the disk as it was given.
            if (wanted is not null || (Of(path) ?? closed) is not { } document || !document.IsSame(document.SavedTextOf(TextDocument<TText>.Own), given)) others.Add(asset);
            if (wanted is null) _given.Remove(path);
            else _given[path] = wanted;
        }
        if (others.Count == 0) return;
        application.Resources.Reload(others);
        Shell.Redraw();
    }

    private async void GiveAllAgain()
    {
        if (await _engine!.ReadyAsync() is null || IsGone) return;
        EngineIsNew();
        foreach (var document in _open) _toGive.Add(Inside(document));
        GiveNow(null);
    }

    /// <summary>The engine was made anew and is ready.</summary>
    protected virtual void EngineIsNew() { }

    // ---- The end

    private void Leave()
    {
        foreach (var document in _open)
            if (!document.IsGone) document.Dispose();
        _open.Clear();
        _told.Clear();
        _toGive.Clear();
        _resting.Clear();
        _withheld.Clear();
        _given.Clear();
    }

    public virtual void Dispose()
    {
        Project.Changed -= Leave;
        Assets.Changed -= FollowDisk;
        if (_documents is not null) _documents.Changed -= LetGoOfClosed;
        if (_engine is not null) _engine.Changed -= GiveAllAgain;
        foreach (var document in _open.ToArray())
        {
            // What is not saved is kept, and offered when the plugin is there again.
            if (document.IsChanged && _documents?.Open.Contains(document) == true) document.Leave();
            else if (!document.IsGone) document.Dispose();
            _toGive.Add(Inside(document));
        }
        _open.Clear();
        GiveNow(null);
        IsGone = true;
        GC.SuppressFinalize(this);
    }
}
