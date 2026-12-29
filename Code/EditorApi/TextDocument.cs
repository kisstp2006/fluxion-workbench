// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using System.Diagnostics.CodeAnalysis;
using Fluxion.SceneText;

namespace Fluxion.Editor.Api;

/// <summary>What a document of texts needs to know of the project it is in.</summary>
/// <param name="OwnFolder">The project's <see cref="IProject.OwnFolder"/>: what is not saved is kept there, and older versions. Neither is where it is empty.</param>
public sealed record TextHome(string OwnFolder)
{
    /// <summary>That of the open project, with what the person has set.</summary>
    public TextHome(IProject project, Workbench.Shell shell) : this(project.OwnFolder)
    {
        Versions = new(project.OwnFolder, shell.Settings);
        AskOfOther = (name, isSaving) => ChangedOutside.Ask(shell, name, isSaving);
        OthersStep = shell.Words["fluxion.shell.changed-outside.step"];
        KeptStep = shell.Words["fluxion.shell.kept.step"];
        Refused = fault => shell.Notify(fault.In(shell.Words), Workbench.NoticeKind.Warning);
        CannotRead = (name, why) => shell.Notify(shell.Words.Say("fluxion.shell.changed-outside.not-read", ("name", name), ("why", why)), Workbench.NoticeKind.Fault);
        CannotSave = (name, why) => shell.Notify(shell.Words.Say("fluxion.shell.changed-outside.not-saved", ("name", name), ("why", why)), Workbench.NoticeKind.Fault);
    }

    /// <summary>All of its files are saved through these.</summary>
    public OlderVersions Versions { get; init; } = new(OwnFolder, static () => OlderVersions.UsuallyKept);
    /// <summary>A file of it is on the disk for the first time, to be given its UUID.</summary>
    public Action<string> Made { get; init; } = static _ => { };
    /// <summary>Asks what is to be of a file that another program changed as well, by the name of its document and whether it is to be saved now.
    /// Without anybody to ask nothing is written over.</summary>
    public Func<string, bool, Task<OtherChange>> AskOfOther { get; init; } = static (_, _) => Task.FromResult(OtherChange.NotNow);
    /// <summary>What the step is called by which a document took what another program wrote.</summary>
    public string OthersStep { get; init; } = "The file was changed";
    /// <summary>What the step is called by which work that was not saved comes back.</summary>
    public string KeptStep { get; init; } = "Unsaved changes";
    /// <summary>Says that what another program wrote cannot be read, and why, by the name of its document.</summary>
    public Action<string, string> CannotRead { get; init; } = static (_, _) => { };
    /// <summary>Says that what was to be written over another program's change could not be, and why, by the name of the file.</summary>
    public Action<string, string> CannotSave { get; init; } = static (_, _) => { };
    /// <summary>Says why a step that was done in several documents at once cannot be taken back, or done again, from one of them.</summary>
    public Action<JoinedFault> Refused { get; init; } = static _ => { };
    /// <summary>What was not saved is kept so long after the last change.</summary>
    public TimeSpan KeepsAfter { get; init; } = TimeSpan.FromSeconds(1);
}

/// <summary>The texts of a document while one step is made: read as they were before it, and given as they are to be.</summary>
public sealed class TextDraft<TText>(Func<Guid, TText?> before) where TText : class
{
    internal Dictionary<Guid, TText?> Given { get; } = [];

    /// <summary>The text of a part, <see cref="TextDocument{TText}.Own"/> for the document's own file. Null for a file that is not there, or is to go.</summary>
    public TText? this[Guid part]
    {
        get => Given.TryGetValue(part, out var given) ? given : before(part);
        set => Given[part] = value;
    }
}

/// <summary>The base of documents that are their text: one file, or several that are changed and saved together, as a file of frames and how its
/// pictures are cut. It has the steps, follows the disk, saves with older versions, and keeps what is not saved for when the editor ends without
/// asking. A step takes back the very bytes. All of it is on the window's thread.
/// <code>
/// document.Change("Rename the animation", draft => draft[Own] = draft[Own]!.With("animations/0/name", "\"run\""));
/// </code></summary>
/// <typeparam name="TText">A text that never changes itself, as <see cref="JsonText"/>.</typeparam>
public abstract class TextDocument<TText> : IJoinsSteps, IGoesBack, IDisposable where TText : class
{
    /// <summary>The document's own file. Any other part has an id of its own, as that of the picture whose settings it is.</summary>
    public static readonly Guid Own = Guid.Empty;

    private const int MostSteps = 500;
    /// <summary>Steps hold whole texts, which each step shares with the next: nothing is read again to take one back. Beyond so many bytes the oldest go.</summary>
    private const long MostHeld = 64L * 1024 * 1024;

    /// <summary>A part as it is on the disk and as it is by now.</summary>
    /// <param name="IsAway">Somebody took its file away while it is worked on.</param>
    /// <param name="IsUndecided">Somebody else wrote what is <paramref name="Saved"/>, and the person did not say yet which of the two stays.</param>
    private readonly record struct Part(TText? Saved, TText? Now, bool IsAway = false, bool IsUndecided = false);
    private readonly record struct Side(Guid Part, TText? Before, TText? Now);
    private sealed class Step(string name, IReadOnlyList<Side> sides)
    {
        public string Name { get; } = name;
        public IReadOnlyList<Side> Sides { get; } = sides;
        public DateTime At { get; } = DateTime.UtcNow;
    }

    private readonly Dictionary<Guid, Part> _parts = [];
    private readonly List<Step> _done = [], _undone = [];
    private readonly KeptStore _kept;
    /// <summary>What goes on with the last step, as the rest of a drag does.</summary>
    private string? _goesOn;
    /// <summary>How many steps lie between what is saved and what is now.</summary>
    private int _sinceSaved;

    /// <param name="path">What tells it from others: its own file, where it has one.</param>
    /// <param name="kind">The whole id of its <see cref="DocumentKindAttribute"/>.</param>
    protected TextDocument(TextHome home, string path, string kind) => (Home, Path, _kept) = (home, System.IO.Path.GetFullPath(path), new(home.OwnFolder, kind));

    protected TextHome Home { get; }

    // ---- What a kind of texts says of itself

    /// <summary>Where the text of a part is on the disk, whole; null where that is gone. The document's own is at <see cref="Path"/>.</summary>
    protected abstract string? FileOf(Guid part);
    /// <summary>The part whose text a file has; null for a file that is none of the document.</summary>
    protected abstract Guid? PartOf(string file);
    /// <exception cref="FormatException">It is no such text.</exception>
    protected abstract TText ReadText(Guid part, byte[] bytes, string file);
    protected abstract ReadOnlyMemory<byte> BytesOf(TText text);
    /// <summary>Whether what is changed here can be done to what somebody else wrote into the file. Else the
    /// person is asked which of the two stays.</summary>
    protected virtual bool Merges(Guid part) => false;
    /// <summary>What was changed from one text to another, done to a third.</summary>
    protected virtual TText? Merge(TText? other, TText? before, TText? now, string file) => now;
    /// <summary>The texts are others, before anybody is told.</summary>
    protected virtual void Follow() { }
    /// <summary>Something is changed step by step and is no step yet: it is to be one now, or nothing.</summary>
    protected virtual void EndOpenEdit() { }

    // ---- The texts

    /// <summary>The text of a part as it is by now; null where there is none.</summary>
    public TText? TextOf(Guid part) => PartNow(part).Now;
    /// <summary>The text of a part as its file has it; null where there is none.</summary>
    public TText? SavedTextOf(Guid part) => PartNow(part).Saved;

    private Part PartNow(Guid part)
    {
        if (_parts.TryGetValue(part, out var known)) return known;
        var read = FirstTextOf(part);
        return _parts[part] = new(read, read);
    }

    /// <summary>What a part is when it is asked for the first time. Who goes on without a file that cannot be read gives null for it.</summary>
    protected virtual TText? FirstTextOf(Guid part) => FromDisk(part);

    /// <summary>Those whose text was asked for, or changed.</summary>
    protected IReadOnlyCollection<Guid> KnownParts => _parts.Keys;
    protected bool IsKnown(Guid part) => _parts.ContainsKey(part);

    /// <summary>Takes a text that was read elsewhere, as beside the window, where none is known yet or there was none.</summary>
    /// <param name="isSaved">False for one that is in no file yet.</param>
    protected void Take(Guid part, TText? text, bool isSaved = true)
    {
        if (_parts.GetValueOrDefault(part) == default) _parts[part] = new(isSaved ? text : null, text);
    }

    /// <summary>Reads the text of a part as the disk has it; null where there is no file. It may be asked beside the window.</summary>
    protected TText? FromDisk(Guid part) => FileOf(part) is { } file && File.Exists(file) ? ReadText(part, File.ReadAllBytes(file), file) : null;

    public bool IsSame(TText? one, TText? other) => ReferenceEquals(one, other) || (one is null ? other is null : other is not null && BytesOf(one).Span.SequenceEqual(BytesOf(other).Span));

    /// <summary>Whether there is something to be saved. What belongs to a file that is gone has nowhere to go, and counts again should that come back.</summary>
    private bool IsChangedPart(Guid id, Part part) => (part.IsAway && part.Now is not null || !IsSame(part.Saved, part.Now)) && FileOf(id) is not null;
    public bool IsChangedOf(Guid part) => _parts.TryGetValue(part, out var known) && IsChangedPart(part, known);
    protected IEnumerable<Guid> ChangedParts => [.. _parts.Where(part => IsChangedPart(part.Key, part.Value)).Select(part => part.Key)];

    // ---- As a document

    public string Path { get; private set; }
    public virtual string Title => System.IO.Path.GetFileName(Path);
    public virtual bool HasTab => true;
    public virtual void Opened() { }
    public bool IsChanged => _parts.Any(part => IsChangedPart(part.Key, part.Value));
    public bool IsGone { get; private set; }
    public string? NextUndo => _done.LastOrDefault()?.Name;
    public string? NextRedo => _undone.LastOrDefault()?.Name;
    public object? StepToUndo => _done.LastOrDefault();
    public object? StepToRedo => _undone.LastOrDefault();
    public DateTime? UndoAt => _done.LastOrDefault()?.At;
    public DateTime? RedoAt => _undone.LastOrDefault()?.At;
    public IReadOnlyList<string> Done => [.. _done.Select(step => step.Name)];
    public IReadOnlyList<string> Undone => [.. Enumerable.Reverse(_undone).Select(step => step.Name)];
    public IReadOnlyList<DateTime> DoneAt => [.. _done.Select(step => step.At)];
    public IReadOnlyList<DateTime> UndoneAt => [.. Enumerable.Reverse(_undone).Select(step => step.At)];
    public event Action? Changed;

    /// <summary>What a file that is to go is read as meanwhile: there is no way yet to say that one is away.</summary>
    protected virtual byte[] BytesOfNone => [];

    public virtual IReadOnlyList<UnsavedFile> Unsaved =>
        [.. ChangedParts.Select(part => (File: FileOf(part), Text: TextOf(part))).Where(part => part.File is not null).Select(part => new UnsavedFile(part.File!, part.Text is { } text ? BytesOf(text).ToArray() : BytesOfNone))];

    public virtual Func<byte[]>? ToBytes => () => TextOf(Own) is { } text ? BytesOf(text).ToArray() : [];

    protected void TellChanged() => Changed.Tell();

    // ---- Steps

    /// <summary>One step. It is none where it changes nothing.</summary>
    /// <param name="goesOnWith">Whatever is changed with the same word until <see cref="EndStep"/> is one step, and each change begins from what was
    /// before the first: a drag tells where it is, not how far it went since.</param>
    /// <returns>Whether something is another now.</returns>
    public bool Change(string name, Action<TextDraft<TText>> change, string? goesOnWith = null)
    {
        EndOpenEdit();
        var last = goesOnWith is not null && goesOnWith == _goesOn && _done.Count > 0 ? _done[^1] : null;
        TText? Before(Guid part) => TryBefore(last, part, out var before) ? before : TextOf(part);
        var draft = new TextDraft<TText>(Before);
        change(draft);
        var sides = draft.Given.Keys.Union(last?.Sides.Select(side => side.Part) ?? []).Select(part => new Side(part, Before(part), draft[part])).ToArray();
        if (sides.All(side => IsSame(side.Now, TextOf(side.Part)))) return false;
        if (last is not null)
        {
            _done.RemoveAt(_done.Count - 1);
            _sinceSaved--;
        }
        // A drag that came back to where it began leaves no step, and the very text it began with.
        foreach (var side in sides) Put(side.Part, IsSame(side.Before, side.Now) ? side.Before : side.Now);
        var isStep = sides.Any(side => !IsSame(side.Before, side.Now));
        _goesOn = isStep ? goesOnWith : null;
        if (isStep) AddStep(name, [.. sides.Where(side => !IsSame(side.Before, side.Now)).Select(side => (side.Part, side.Before))]);
        else
        {
            _undone.Clear();
            Tell();
        }
        if (last is not null) JoinedSteps.GoOn(last, isStep ? _done[^1] : null);
        return true;
    }

    /// <summary>What a step has a part before it, where it is about that part.</summary>
    private static bool TryBefore(Step? step, Guid part, out TText? before)
    {
        before = null;
        foreach (var side in step?.Sides ?? [])
            if (side.Part == part)
            {
                before = side.Before;
                return true;
            }
        return false;
    }

    /// <summary>What comes next is another step, though it be of the same.</summary>
    public void EndStep() => _goesOn = null;

    /// <summary>Gives a part another text at once, for one who then says with <see cref="AddStep"/> what it was before.</summary>
    protected void Put(Guid part, TText? text) => _parts[part] = PartNow(part) with { Now = text };

    /// <summary>What was put is one step.</summary>
    protected void AddStep(string name, IReadOnlyList<(Guid Part, TText? Before)> befores)
    {
        _done.Add(new(name, [.. befores.Select(side => new Side(side.Part, side.Before, TextOf(side.Part)))]));
        _undone.Clear();
        _sinceSaved++;
        DropOldest();
        Tell();
    }

    private void DropOldest()
    {
        long HeldBy(Step step) => step.Sides.Sum(side => side.Before is { } text ? (long)BytesOf(text).Length : 0);
        var held = 0L;
        var kept = 0;
        for (; kept < Math.Min(_done.Count, MostSteps); kept++)
        {
            held += HeldBy(_done[^(kept + 1)]);
            if (held > MostHeld && kept > 0) break;
        }
        _done.RemoveRange(0, _done.Count - kept);
    }

    /// <summary>What somebody else wrote is a step as others are, so that what was done here before can still be taken back. It is saved already.</summary>
    /// <param name="sides">What is another by now, with what it was before.</param>
    private void AddStepOfOthers(IReadOnlyList<Side> sides)
    {
        if (sides.Count == 0) return;
        _done.Add(new(Home.OthersStep, sides));
        _undone.Clear();
        _goesOn = null;
        DropOldest();
    }

    public bool Undo() => JoinedSteps.Turn(this, isForth: false, Home.Refused);
    public bool Redo() => JoinedSteps.Turn(this, isForth: true, Home.Refused);

    bool IJoinsSteps.EndsChange()
    {
        EndOpenEdit();
        return true;
    }

    bool IJoinsSteps.HasStep(object step, bool isUndone) => !IsGone && step is Step own && (isUndone ? _undone : _done).Contains(own);
    bool IJoinsSteps.TurnAlone(bool isForth) => TurnAlone(isForth);

    private bool TurnAlone(bool isForth) => isForth ? Move(_undone, _done, 1, side => (side.Now, side.Before)) : Move(_done, _undone, -1, side => (side.Before, side.Now));

    private bool Move(List<Step> from, List<Step> to, int way, Func<Side, (TText? Wanted, TText? Is)> of)
    {
        EndOpenEdit();
        if (from is not [.., var step]) return false;
        _goesOn = null;
        from.RemoveAt(from.Count - 1);
        to.Add(step);
        _sinceSaved += way;
        foreach (var side in step.Sides)
        {
            var (wanted, was) = of(side);
            var now = TextOf(side.Part);
            // Somebody else may have written the file since: only what the step did is taken back then.
            Put(side.Part, IsSame(now, was) || !Merges(side.Part) ? wanted : Merge(now, was, wanted, FileOf(side.Part) ?? ""));
        }
        Tell();
        return true;
    }

    private void Tell()
    {
        Follow();
        KeepSoon();
        Changed.Tell();
    }

    // ---- On the disk

    /// <summary>Writes each file that is another here, and takes away those that say nothing any more. Where another program changed one of them since,
    /// and both changes cannot be in it, nothing is written: the person is asked first. What was changed together with it is saved too.</summary>
    public void Save() => JoinedSteps.Save(this);
    bool IJoinsSteps.SaveAlone() => Save(isSaveOver: false);

    public void SaveBeside()
    {
        EndOpenEdit();
        Save([.. ChangedParts.Where(part => part != Own)]);
    }

    private bool Save(bool isSaveOver)
    {
        EndOpenEdit();
        Guid[] parts = [.. ChangedParts];
        if (!isSaveOver && parts.Any(IsOthers))
        {
            _ = AskOfOther(isSaving: true);
            return false;
        }
        Save(parts);
        return true;
    }

    /// <summary>Whether saving a part would write over what somebody else did.</summary>
    private bool IsOthers(Guid part)
    {
        if (FileOf(part) is not { } file || !File.Exists(file)) return false;
        var (saved, now, _, isUndecided) = PartNow(part);
        var disk = File.ReadAllBytes(file);
        if (IsText(disk, now) || !isUndecided && IsText(disk, saved)) return false;
        return !Merges(part) || !TryRead(part, disk, file, out _);
    }

    private bool _isAsking;

    /// <summary>Asks which of the two stays, and does so.</summary>
    /// <param name="isSaving">The person wants it saved now, and not only heard of the change.</param>
    private async Task AskOfOther(bool isSaving)
    {
        if (_isAsking || IsGone) return;
        _isAsking = true;
        try
        {
            var answer = await Home.AskOfOther(Title, isSaving);
            if (IsGone) return;
            switch (answer)
            {
                case OtherChange.TakeTheirs: TakeTheirs(); break;
                case OtherChange.SaveOver: SaveOver(); break;
                case OtherChange.KeepMine:
                    foreach (var (part, known) in _parts.ToArray()) _parts[part] = known with { IsUndecided = false };
                    break;
            }
        }
        catch (Exception fault) when (IsBroken(fault) || fault is IOException or UnauthorizedAccessException) { Home.CannotRead(Title, fault.Message); }
        finally { _isAsking = false; }
    }

    private void SaveOver()
    {
        try { JoinedSteps.Save(this, () => Save(isSaveOver: true)); }
        catch (OthersNotSavedException others)
        {
            foreach (var (path, fault) in others.Faults) Home.CannotSave(System.IO.Path.GetFileName(path), fault.Message);
        }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException) { Home.CannotSave(Title, fault.Message); }
    }

    /// <summary>All of it is as the disk has it, as if it were opened anew.</summary>
    private void TakeTheirs()
    {
        EndOpenEdit();
        // Read before anything is given up: one that is broken leaves all as it is.
        var read = ChangedParts.Select(part => (Part: part, Text: FromDisk(part))).ToArray();
        AddStepOfOthers([.. read.Select(part => new Side(part.Part, TextOf(part.Part), part.Text))]);
        foreach (var (part, text) in read) _parts[part] = new(text, text);
        _sinceSaved = 0;
        JoinedSteps.Saved(this);
        Tell();
    }

    private void Save(IReadOnlyList<Guid> parts)
    {
        EndStep();
        // The document's own file comes last: where one before it cannot be written, it only is not saved yet.
        foreach (var part in parts.OrderBy(part => part == Own))
        {
            if (FileOf(part) is not { } file) continue;
            var (saved, now, _, _) = PartNow(part);
            var disk = File.Exists(file) ? File.ReadAllBytes(file) : null;
            // Where the document's own file is gone, all of it is written again and not only what was changed.
            if (Merges(part) && !(part == Own && disk is null) && !IsText(disk, saved) && TryRead(part, disk, file, out var other)) now = Merge(other, saved, now, file);
            if (now is null) Home.Versions.Delete(file);
            else if (!IsText(disk, now))
            {
                Home.Versions.Save(BytesOf(now), file);
                if (disk is null) Home.Made(file);
            }
            _parts[part] = new(now, now);
        }
        _sinceSaved = 0;
        if (IsChanged) KeepSoon();
        else
        {
            ForgetKept();
            JoinedSteps.Saved(this);
        }
        Follow();
        Changed.Tell();
    }

    private bool IsText(byte[]? bytes, TText? text) => bytes is null ? text is null : text is not null && BytesOf(text).Span.SequenceEqual(bytes);

    /// <summary>Reads what the disk has; false where that is broken, as while another program writes it.</summary>
    private bool TryRead(Guid part, byte[]? bytes, string file, out TText? text)
    {
        text = null;
        try
        {
            if (bytes is not null) text = ReadText(part, bytes, file);
            return true;
        }
        catch (Exception broken) when (IsBroken(broken)) { return false; }
    }

    private static bool IsBroken(Exception fault) => fault is FormatException or SceneTextException or System.Text.Json.JsonException or ArgumentException;

    /// <summary>Files were written by others: what was not changed here is taken as they are, and what was is done to them where it can be.</summary>
    /// <param name="which">Null for all that are known.</param>
    /// <returns>Whether somebody else changed the same as is changed here, so that the person is asked which of the two it is to be.</returns>
    public bool FollowDisk(IReadOnlyCollection<Guid>? which = null)
    {
        var (isOther, isOurs, others) = (false, false, new List<Side>());
        foreach (var part in _parts.Keys.Where(part => which?.Contains(part) != false).ToArray())
        {
            var known = _parts[part];
            byte[]? disk;
            try { disk = FileOf(part) is { } file && File.Exists(file) ? File.ReadAllBytes(file) : null; }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException) { continue; }
            var isAway = disk is null && (part == Own || !Merges(part)) && known.Saved is not null;
            if (isAway || IsText(disk, known.Saved))
            {
                if (isAway == known.IsAway) continue;
                _parts[part] = known with { IsAway = isAway };
                isOther = true;
                continue;
            }
            // One that is broken is looked at again when it is written the next time.
            if (!TryRead(part, disk, FileOf(part)!, out var text)) continue;
            isOther = true;
            var isChanged = !IsSame(known.Saved, known.Now);
            if (!Merges(part) && !isChanged) others.Add(new(part, known.Now, text));
            isOurs |= isChanged && !Merges(part) && !IsSame(text, known.Now);
            _parts[part] = new(text, !isChanged ? text : Merges(part) ? Merge(text, known.Saved, known.Now, FileOf(part)!) : known.Now, IsUndecided: isChanged && !Merges(part) && !IsSame(text, known.Now));
        }
        AddStepOfOthers(others);
        Follow();
        // Files may have moved, too, and what is kept says where they are.
        if (IsChanged) KeepSoon();
        else if (isOther) ForgetKept();
        if (!isOther) return false;
        Changed.Tell();
        if (isOurs) _ = AskOfOther(isSaving: false);
        return isOurs;
    }

    public virtual Action<string>? GoTo => path =>
    {
        Path = System.IO.Path.GetFullPath(path);
        // At once, and in the place of what is kept: a program that ends now leaves the work with one path or the other.
        KeepNow();
        Changed.Tell();
    };

    // ---- Older versions

    public virtual IReadOnlyList<string> FilesWithVersions => [.. _parts.Keys.Select(FileOf).OfType<string>().Where(file => Home.Versions.Of(file).Count > 0)];
    public IReadOnlyList<OlderVersion> VersionsOf(string file) => Home.Versions.Of(file);

    public Func<byte[], VersionLook> LookAt(string file)
    {
        var now = PartOf(file) is { } part && TextOf(part) is { } text ? BytesOf(text) : default;
        return version => VersionLook.OfLines(version, now.Span);
    }

    public bool GoBack(string file, byte[] version, string stepName)
    {
        if (PartOf(file) is not { } part) return false;
        EndStep();
        var text = ReadText(part, version, file);
        return Change(stepName, draft => draft[part] = text);
    }

    // ---- What is not saved, kept for when the program ends without asking

    private readonly Lock _keeping = new();
    private Timer? _keeps;

    private void KeepNow()
    {
        if (Home.OwnFolder.Length == 0 || IsGone) return;
        lock (_keeping) _keeps ??= new(static _ => { });
        Keep(WorkNow().Work);
    }

    private void KeepSoon()
    {
        if (Home.OwnFolder.Length == 0 || IsGone) return;
        var (work, isAny) = WorkNow();
        // What was taken back is not to come again.
        if (!isAny)
        {
            ForgetKept();
            return;
        }
        lock (_keeping)
        {
            _keeps?.Dispose();
            _keeps = new(_ => Keep(work), null, Home.KeepsAfter, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>What is not saved, taken on the window's thread, for it to be written beside it. Without the last step it is as before the one done last.</summary>
    /// <returns>And whether there is any.</returns>
    private (Func<(int Steps, IReadOnlyList<KeptFile> Files)> Work, bool IsAny) WorkNow()
    {
        var last = _done.LastOrDefault();
        var files = new List<(string File, TText? Saved, TText? WithoutLast, TText? Now)>();
        foreach (var (part, (saved, now, isAway, _)) in _parts)
        {
            if (!TryBefore(last, part, out var before)) before = now;
            if ((isAway || !IsSame(saved, now) || !IsSame(saved, before)) && FileOf(part) is { } file) files.Add((file, isAway ? null : saved, before, now));
        }
        var steps = Math.Max(Math.Abs(_sinceSaved), 1);
        byte[]? Of(TText? text) => text is null ? null : BytesOf(text).ToArray();
        return (() => (steps, [.. files.Select(file => new KeptFile(file.File, Of(file.Saved), Of(file.WithoutLast), Of(file.Now)))]), files.Count > 0);
    }

    private void Keep(Func<(int Steps, IReadOnlyList<KeptFile> Files)> work)
    {
        lock (_keeping)
        {
            if (_keeps is null) return;
            var (steps, files) = work();
            try
            {
                if (files.Count == 0) _kept.Forget();
                else _kept.Write(Path, steps, files);
            }
            catch (Exception fault) when (fault is IOException or UnauthorizedAccessException) { }
        }
    }

    private void ForgetKept()
    {
        lock (_keeping)
        {
            _keeps?.Dispose();
            _keeps = null;
            _kept.Forget();
        }
    }

    /// <summary>Gives back what was not saved when the program or the plugin ended, as a step that can be taken back.</summary>
    /// <returns>How many files are others by it; none where it could not be, and then it lies there as before.</returns>
    public int TakeKept(KeptWork work, bool withoutLast)
    {
        var texts = new List<(Guid Part, TText? Text)>();
        var files = KeptStore.FilesOf(work);
        foreach (var file in files)
        {
            // One that was deleted or moved since by somebody else is let be.
            if (PartOf(file.File) is not { } part || part != Own && FileOf(part) is null) continue;
            var wanted = withoutLast ? file.WithoutLast : file.Now;
            if (!TryRead(part, wanted, file.File, out var text) || !TryRead(part, file.Saved, file.File, out var saved)) return 0;
            var disk = SavedTextOf(part);
            texts.Add((part, Merges(part) && !IsSame(disk, saved) ? Merge(disk, saved, text, file.File) : text));
        }
        if (files.Count == 0 || !_kept.GoOnWith(work)) return 0;
        var others = texts.Count(text => !IsSame(TextOf(text.Part), text.Text));
        Change(Home.KeptStep, draft =>
        {
            foreach (var (part, text) in texts) draft[part] = text;
        });
        if (!IsChanged) ForgetKept();
        return others;
    }

    /// <summary>The program or the plugin ends, and nobody was asked: what is not saved is there again when it is back.</summary>
    public virtual void Leave()
    {
        if (IsGone) return;
        if (IsChanged) KeepNow();
        else ForgetKept();
        IsGone = true;
        LetGoOfKept();
    }

    private void LetGoOfKept()
    {
        lock (_keeping)
        {
            _keeps?.Dispose();
            _keeps = null;
            _kept.Dispose();
        }
    }

    /// <summary>It was closed by the person, who knows what was not saved.</summary>
    [SuppressMessage("Usage", "CA1816", Justification = "Nothing here has a finalizer.")]
    public virtual void Dispose()
    {
        if (IsGone) return;
        IsGone = true;
        ForgetKept();
    }
}

/// <summary>A <see cref="TextDocument{TText}"/> of JSON files.</summary>
public abstract class JsonTextDocument(TextHome home, string path, string kind) : TextDocument<JsonText>(home, path, kind)
{
    protected override byte[] BytesOfNone => "{}"u8.ToArray();
    protected override JsonText ReadText(Guid part, byte[] bytes, string file) => JsonText.Read(bytes, file);
    protected override ReadOnlyMemory<byte> BytesOf(JsonText text) => text.Bytes;
    protected override JsonText? Merge(JsonText? other, JsonText? before, JsonText? now, string file) => JsonTexts.Onto(other, before, now, file);
}
