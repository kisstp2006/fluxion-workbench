// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>What is known of the project's files of a kind: each is read beside the window when it is first asked for, and again when it is another, whether on the
/// disk, on a page that has it open or by the engine. A plugin derives its service from it.</summary>
/// <remarks>On the window's thread, but for what <see cref="Reading"/> gives.</remarks>
public abstract class KnownFiles<TKnown> : IDisposable where TKnown : class
{
    private readonly IEngine? _engine;
    /// <summary>By their paths from the project's folder; null while one is read for the first time.</summary>
    private readonly Dictionary<string, TKnown?> _known = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Those that are being read, and those of them that are another again meanwhile.</summary>
    private readonly HashSet<string> _reading = new(StringComparer.OrdinalIgnoreCase), _again = new(StringComparer.OrdinalIgnoreCase);
    private GameApplication? _followed;
    private bool _isGone;

    protected KnownFiles(Shell shell, IProject project, IAssets assets, IEngine? engine)
    {
        (Shell, Project, Assets, _engine) = (shell, project, assets, engine);
        project.Changed += Forget;
        assets.Changed += FollowDisk;
        assets.NamelessChanged += FollowNameless;
        if (engine is null) return;
        engine.Changed += FollowEngine;
        engine.Leaving += LeaveEngine;
        FollowEngine();
    }

    protected Shell Shell { get; }
    protected IProject Project { get; }
    protected IAssets Assets { get; }
    /// <summary>The files as the engine has them, with what is open and not saved; null until it is ready.</summary>
    protected GameFiles? Files => _followed?.Files;

    /// <summary>One of them was read.</summary>
    public event Action? Changed;
    /// <summary>The same with its path.</summary>
    public event Action<string>? WasRead;

    /// <summary>What is known of a file; null while it is read for the first time, after which <see cref="Changed"/> is raised.</summary>
    /// <param name="path">From the project's folder.</param>
    public TKnown? Of(string path)
    {
        if (_known.TryGetValue(path, out var known)) return known;
        _known[path] = null;
        Read(path);
        return null;
    }

    /// <summary>Whether a file that was asked for is being read now. One of which nothing is known and that is not cannot be read.</summary>
    public bool IsBeingRead(string path) => _reading.Contains(path);

    // ---- What a kind of files says of itself

    /// <summary>Gathers what is needed to read a file, and gives what reads it, which is run beside the window: that gives null where the file is as it was, or
    /// cannot be read.</summary>
    protected abstract Func<TKnown?>? Reading(string path, TKnown? before);

    /// <summary>Whether the engine is needed to read one, as for what a file takes in from the engine's own. All are read again then when that is ready, and else only those
    /// that it has another text of.</summary>
    protected virtual bool IsReadWithEngine => true;

    /// <summary>What was read, and what is kept of what was known until now.</summary>
    protected virtual TKnown Joined(TKnown read, TKnown? before) => read;

    /// <summary>Whether a file is another because others are. A part of a file, as a graph's shader, is another with it.</summary>
    /// <param name="others">Their paths from the project's folder, and their ids.</param>
    protected virtual bool IsTouched(string path, TKnown? known, IReadOnlySet<string> others) =>
        others.Contains(path) || path.LastIndexOf(AssetDatabase.PartSeparator) is > 0 and var end && others.Contains(path[..end]);

    /// <summary>What stands in a file by now: as the engine has it, which knows what others changed and did not save, and else as on the disk. Any thread asks.</summary>
    protected static byte[]? BytesOf(GameFiles? files, string folder, string path)
    {
        if (files?.TryReadBytes(GameFiles.ProjectScheme + path, out var bytes) == true) return bytes;
        try { return File.ReadAllBytes(Path.Combine(folder, path)); }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException) { return null; }
    }

    // ---- Reading

    private async void Read(string path)
    {
        // One at a time of each file, so that what was typed last is what is known in the end.
        if (!_reading.Add(path))
        {
            _again.Add(path);
            return;
        }
        var known = _known[path];
        var reading = Reading(path, known);
        // One that was read before is another now, and somebody looks at it: it goes before those that nobody asked for yet.
        var read = reading is null ? null : await Task.Factory.StartNew(reading, CancellationToken.None, TaskCreationOptions.DenyChildAttach, known is null ? FirstLooks.Taker : TaskScheduler.Default);
        Shell.Post(() =>
        {
            _reading.Remove(path);
            if (_isGone || !_known.TryGetValue(path, out var now)) return;
            if (read is not null)
            {
                _known[path] = Joined(read, now);
                Changed.Tell();
                WasRead.Tell(path);
            }
            if (_again.Remove(path)) Read(path);
        });
    }

    // ---- When a file is another

    /// <summary>Has a file read again that somebody asked for, as when it is typed in.</summary>
    protected void ReadAgain(string path)
    {
        if (_known.ContainsKey(path)) Read(path);
    }

    /// <summary>All are read again, as where what they are read with is another.</summary>
    protected void ReadAgain() => ReadAgain((IReadOnlySet<string>?)null);

    /// <summary>Has all that is known told again as it is, without reading it: for who asks something else with it, as the code, that is another now.</summary>
    protected void TellAgain()
    {
        foreach (var path in _known.Where(static each => each.Value is not null).Select(static each => each.Key).ToArray()) WasRead.Tell(path);
        Changed.Tell();
    }

    private void ReadAgain(IReadOnlySet<string>? others)
    {
        foreach (var path in _known.Where(each => others is null || IsTouched(each.Key, each.Value, others)).Select(static each => each.Key).ToArray()) Read(path);
    }

    private static IReadOnlySet<string> SetOf(IEnumerable<string> names) => names.ToHashSet(StringComparer.OrdinalIgnoreCase);

    private void FollowDisk(IReadOnlyCollection<AssetId>? which) => Shell.Post(() =>
        ReadAgain(which is null ? null : SetOf(which.SelectMany(id => Assets.Find(id) is { } asset ? (string[])[id.ToString(), asset.Path] : [id.ToString()]))));

    private void FollowNameless(IReadOnlyCollection<string> paths) => Shell.Post(() => ReadAgain(SetOf(paths)));

    private void FollowReloaded(IReadOnlyCollection<string> paths) =>
        ReadAgain(SetOf(paths.Where(static path => path.StartsWith(GameFiles.ProjectScheme, StringComparison.Ordinal)).Select(static path => path[GameFiles.ProjectScheme.Length..])));

    /// <summary>Somebody holds another text of a file, which is not saved. The engine tells of it only where it has something of that file.</summary>
    private void FollowLaid(string path) => FollowReloaded([path]);

    private async void FollowEngine()
    {
        if (await _engine!.ReadyAsync() is not { } application || application == _followed || _isGone) return;
        LeaveEngine();
        _followed = application;
        application.Resources.Reloaded += FollowReloaded;
        application.Files.Laid += FollowLaid;
        ReadAgain(IsReadWithEngine ? null : SetOf(_known.Keys.Where(path => application.Files.IsLaid(GameFiles.ProjectScheme + path))));
    }

    private void LeaveEngine()
    {
        if (_followed is not null)
        {
            _followed.Resources.Reloaded -= FollowReloaded;
            _followed.Files.Laid -= FollowLaid;
        }
        _followed = null;
    }

    private void Forget() => _known.Clear();

    public virtual void Dispose()
    {
        _isGone = true;
        Project.Changed -= Forget;
        Assets.Changed -= FollowDisk;
        Assets.NamelessChanged -= FollowNameless;
        if (_engine is null) return;
        _engine.Changed -= FollowEngine;
        _engine.Leaving -= LeaveEngine;
        LeaveEngine();
    }
}

/// <summary>A project may have hundreds of files, each of many megabytes: as it opens those of all kinds together are looked through a few at a time, so that what is waited
/// for meanwhile finds threads that are free.</summary>
internal static class FirstLooks
{
    private const int CoresForEach = 4;

    public static TaskScheduler Taker { get; } = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, Math.Max(Environment.ProcessorCount / CoresForEach, 1)).ConcurrentScheduler;
}

/// <summary>Tells what is wrong in all of the project's files of a kind among the problems, that of a file at once and as it is now, saved or not. A plugin derives
/// a service from it and asks for that when it starts.</summary>
public abstract class FileProblems<TKnown> : IDisposable where TKnown : class
{
    private readonly string _finder;
    private readonly IProject _project;
    private readonly IAssets _assets;
    private readonly ProblemTeller _problems;
    private readonly KnownFiles<TKnown> _files;
    /// <summary>The files that something was said of.</summary>
    private readonly HashSet<string> _told = new(StringComparer.OrdinalIgnoreCase);
    private bool _isGone;

    /// <param name="editor">That of the plugin that tells them.</param>
    protected FileProblems(IEditorContext editor, Shell shell, IProject project, IAssets assets, KnownFiles<TKnown> files)
    {
        (_finder, Shell, _project, _assets, _problems, _files) = (editor.PluginId + "/", shell, project, assets, new(editor, shell), files);
        files.WasRead += Tell;
        assets.Changed += LookForMore;
        assets.NamelessChanged += LookForMore;
        LookForMore(null);
    }

    protected Shell Shell { get; }

    /// <summary>Gives what tells whether a file is of the kind.</summary>
    protected abstract Func<string, bool> Which();

    /// <param name="whole">The same path from the drive on.</param>
    protected abstract IEnumerable<Problem> ProblemsOf(string path, string whole, TKnown known);

    /// <summary>Has each file read that was not yet; one that was is read again by itself.</summary>
    private void LookForMore(object? which) => Shell.Post(async () =>
    {
        await _assets.Known;
        if (_isGone) return;
        var isOf = Which();
        var paths = _assets.Files.Where(asset => asset.Part is null && isOf(asset.Path)).Select(static asset => asset.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths) _files.Of(path);
        foreach (var gone in _told.Where(path => !paths.Contains(path)).ToArray()) Set(gone, []);
    });

    private void Tell(string path) => Set(path, _files.Of(path) is { } known ? [.. ProblemsOf(path, Path.GetFullPath(Path.Combine(_project.Folder, path)), known)] : []);

    private void Set(string path, IReadOnlyList<Problem> problems)
    {
        if (problems.Count == 0 && !_told.Remove(path)) return;
        if (problems.Count > 0) _told.Add(path);
        _problems.Set(_finder + path, problems);
    }

    public virtual void Dispose()
    {
        _isGone = true;
        _files.WasRead -= Tell;
        _assets.Changed -= LookForMore;
        _assets.NamelessChanged -= LookForMore;
        foreach (var path in _told) _problems.Set(_finder + path);
    }
}
