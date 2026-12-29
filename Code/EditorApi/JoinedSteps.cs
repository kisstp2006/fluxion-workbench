// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Plugins.Kernel;

namespace Fluxion.Editor.Api;

/// <summary>Why a step that is one with those of other documents cannot be taken back or done again from here.</summary>
/// <param name="Other">The document that stands in the way.</param>
/// <param name="First">The step that has to be taken back, or done again, there first; null where that document has gone on since and has it no more.</param>
/// <param name="IsForth">It was to be done again.</param>
public sealed record JoinedFault(string Other, string? First, bool IsForth)
{
    public string In(Words words) => First is null ? words.Say("fluxion.shell.joined.gone", ("document", Other))
        : words.Say(IsForth ? "fluxion.shell.joined.redo-first" : "fluxion.shell.joined.undo-first", ("document", Other), ("step", First));
}

/// <summary>On a document whose steps can be one with those of others, whatever kinds of documents they are: a scene with the animations that name its things. Its undo and redo are
/// those of <see cref="JoinedSteps.Turn"/>, and its save that of <see cref="JoinedSteps.Save"/>, which ask it for its own part by what is here.</summary>
/// <remarks>What <see cref="ISteps.StepToUndo"/> gives has to be the very same object for as long as the document has that step, taken back or not.</remarks>
public interface IJoinsSteps : IDocument
{
    /// <summary>Makes a step of what is being changed in it, or gives that up.</summary>
    /// <returns>False where its steps cannot be turned now, as while something is dragged. The person is told why where they do not see it.</returns>
    bool EndsChange();

    /// <summary>Whether a step is among those that can be done again, or else among those that can be taken back. A document that is closed has none.</summary>
    bool HasStep(object step, bool isUndone);

    /// <summary>Takes back its next step, or does it again, without the others that are one with it.</summary>
    bool TurnAlone(bool isForth);

    /// <summary>Saves it without the others, and says so by <see cref="JoinedSteps.Saved"/> once that is done.</summary>
    /// <returns>False where nothing was written, as the person has to say first what is to be.</returns>
    bool SaveAlone();
}

/// <summary>A document was saved, and what was changed together with it as far as that could be: these files could not be written, and are not saved yet.</summary>
/// <param name="faults">Each file with what stood in the way.</param>
public sealed class OthersNotSavedException(IReadOnlyList<(string Path, Exception Fault)> faults) : IOException(string.Join(Environment.NewLine, faults.Select(static each => $"{each.Path}: {each.Fault.Message}")))
{
    public IReadOnlyList<(string Path, Exception Fault)> Faults { get; } = faults;
}

/// <summary>Has steps of several documents be one: whoever takes it back in one of them, or does it again, does so in all, and who saves one saves what was changed together with it.
/// <code>
/// using (var edit = scene.Edit("Rename the lamp")) { edit.Set(lamp, "name", "\"Lantern\""); edit.Commit(); }
/// animation.Change("Rename the lamp", tracks => tracks.RenameRole("Lamp", "Lantern"));
/// JoinedSteps.JoinLast(scene, animation);
/// </code></summary>
/// <remarks>On the window's thread.</remarks>
public static class JoinedSteps
{
    /// <summary>One document's part of a step. Neither the document nor its step is held here: it goes with the document's own history.</summary>
    private sealed class Part(IJoinsSteps document, object step)
    {
        private readonly WeakReference<IJoinsSteps> _document = new(document);
        private WeakReference<object> _step = new(step);

        /// <summary>What the document was called.</summary>
        public string Title { get; } = document.Title;
        /// <summary>Whether what the file has and what the document has are apart by this step.</summary>
        public bool IsUnsaved { get; set; } = true;
        public object? Step => _step.TryGetTarget(out var step) ? step : null;
        /// <summary>Null once it is closed.</summary>
        public IJoinsSteps? Document => _document.TryGetTarget(out var document) && !document.IsGone ? document : null;

        public void GoOnAs(object step) => _step = new(step);
        public bool IsAmong(bool isUndone) => Document is { } document && Step is { } step && document.HasStep(step, isUndone);
    }

    private sealed class Joint
    {
        public List<Part> Parts { get; } = [];
        public Part? Of(IJoinsSteps document) => Parts.Find(part => part.Document == document);
    }

    private static readonly ConditionalWeakTable<object, Joint> OfStep = [];
    /// <summary>The steps by which a document is another than its file, and that are one with others.</summary>
    private static readonly ConditionalWeakTable<IJoinsSteps, HashSet<Joint>> Unsaved = [];

    /// <summary>Has the last step of each of these be one with the others, as where one value was given to many files, or was taken out of one and written into another. Steps
    /// that are one with more already bring those along. A document whose steps cannot be joined, or that has none, is passed over.</summary>
    /// <param name="documents">Each of them made a step just now.</param>
    public static void JoinLast(params IReadOnlyCollection<IDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var last = documents.OfType<IJoinsSteps>().Distinct().Select(static document => (Document: document, Step: document.StepToUndo)).Where(static each => each.Step is not null).ToArray();
        var known = last.Select(static each => OfStep.TryGetValue(each.Step!, out var joint) ? joint : null).OfType<Joint>().Distinct().ToArray();
        var parts = known.SelectMany(static joint => joint.Parts).ToList();
        foreach (var (document, step) in last)
            if (!parts.Exists(part => part.Step == step)) parts.Add(new(document, step!));
        // A document has one part in a step: another step of it is another one.
        if (parts.Count < 2 || parts.Where(static part => part.Document is not null).GroupBy(static part => part.Document).Any(static own => own.Count() > 1)) return;
        var one = known.FirstOrDefault() ?? new Joint();
        foreach (var part in parts.Except(one.Parts).ToArray()) one.Parts.Add(part);
        foreach (var part in one.Parts)
        {
            if (part.Step is { } step) OfStep.AddOrUpdate(step, one);
            if (part.Document is not { } document) continue;
            var unsaved = Unsaved.GetOrCreateValue(document);
            unsaved.ExceptWith(known);
            if (part.IsUnsaved) unsaved.Add(one);
        }
    }

    /// <summary>A step took the place of another, as each move of a drag does: it is one with what that was one with.</summary>
    /// <param name="asStep">Null where the drag came back to where it began, and leaves none.</param>
    public static void GoOn(object step, object? asStep)
    {
        if (!OfStep.TryGetValue(step, out var joint) || joint.Parts.Find(part => part.Step == step) is not { } own) return;
        OfStep.Remove(step);
        if (asStep is not null)
        {
            own.GoOnAs(asStep);
            OfStep.AddOrUpdate(asStep, joint);
            return;
        }
        joint.Parts.Remove(own);
        if (own.Document is { } document && Unsaved.TryGetValue(document, out var joints)) joints.Remove(joint);
    }

    /// <summary>Takes back the next step of a document, or does it again, in all documents in which it is one.</summary>
    /// <param name="refused">Is told why, where another document stands in the way.</param>
    /// <returns>False where nothing was done in any of them.</returns>
    public static bool Turn(IJoinsSteps from, bool isForth, Action<JoinedFault> refused)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(refused);
        if (!from.EndsChange() || (isForth ? from.StepToRedo : from.StepToUndo) is not { } step) return false;
        if (!OfStep.TryGetValue(step, out var joint) || joint.Of(from) is not { } own) return from.TurnAlone(isForth);
        if (joint.Parts.Exists(part => part != own && part.Document?.EndsChange() == false)) return false;

        // Taken back where it still can be: whoever has gone on without it keeps what was written there. It is not done again without all of them.
        var others = joint.Parts.Where(part => part != own).ToList();
        var able = others.Where(part => part.IsAmong(isUndone: isForth)).ToList();
        if (isForth && others.Except(able).FirstOrDefault() is { } gone)
        {
            refused(new(gone.Document?.Title ?? gone.Title, null, isForth));
            return false;
        }
        foreach (var document in able.Select(static part => part.Document!))
            if (joint.Of(document)!.Step != (isForth ? document.StepToRedo : document.StepToUndo))
            {
                refused(new(document.Title, isForth ? document.NextRedo : document.NextUndo, isForth));
                return false;
            }

        var turned = new Stack<Part>();
        foreach (var part in able.Prepend(own))
            if (part.Document!.TurnAlone(isForth)) turned.Push(part);
            else
            {
                // It is one step: where one of them says no it is done nowhere.
                foreach (var done in turned) done.Document!.TurnAlone(!isForth);
                return false;
            }
        foreach (var part in turned) TurnSaved(joint, part);
        return true;
    }

    /// <summary>Takes back the next step of a document, or does it again, in that one alone, as where another that it was one with was closed and is as its file again.</summary>
    /// <returns>False where nothing was done.</returns>
    public static bool TurnWithoutOthers(IJoinsSteps document, bool isForth)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!document.EndsChange() || (isForth ? document.StepToRedo : document.StepToUndo) is not { } step || !document.TurnAlone(isForth)) return false;
        if (OfStep.TryGetValue(step, out var joint) && joint.Of(document) is { } own) TurnSaved(joint, own);
        return true;
    }

    /// <summary>What was saved with a step is another than its file once that is taken back, and the same again once it is done again.</summary>
    private static void TurnSaved(Joint joint, Part part)
    {
        part.IsUnsaved = !part.IsUnsaved;
        var unsaved = Unsaved.GetOrCreateValue(part.Document!);
        if (part.IsUnsaved) unsaved.Add(joint);
        else unsaved.Remove(joint);
    }

    /// <summary>Saves a document with all that was changed together with it: what was taken out of one file and written into another is to be on the disk in both.</summary>
    /// <remarks>Where the person is asked first of the document itself, or it cannot be written, the others wait as well.</remarks>
    /// <param name="saveAlone">Saves the document itself where that is to be done otherwise than by its <see cref="IJoinsSteps.SaveAlone"/>.</param>
    /// <exception cref="OthersNotSavedException">Some of the others could not be written.</exception>
    public static void Save(IJoinsSteps document, Func<bool>? saveAlone = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var others = ChangedWith(document);
        if ((saveAlone ?? document.SaveAlone)()) SaveEach(others);
    }

    /// <summary>Saves each of them, also after one that cannot be written.</summary>
    /// <exception cref="OthersNotSavedException">Some could not be written.</exception>
    public static void SaveEach(IEnumerable<IJoinsSteps> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var faults = new List<(string Path, Exception Fault)>();
        foreach (var document in documents)
            try { document.SaveAlone(); }
            catch (Exception fault) { faults.Add((document.Path, fault)); }
        if (faults.Count > 0) throw new OthersNotSavedException(faults);
    }

    /// <summary>What was changed together with a document since that was saved, and what was with those, as far as it is not saved.</summary>
    public static IReadOnlyList<IJoinsSteps> ChangedWith(IJoinsSteps document)
    {
        var (found, next) = (new List<IJoinsSteps> { document }, 0);
        for (; next < found.Count; next++)
            foreach (var part in Unsaved.TryGetValue(found[next], out var joints) ? joints.SelectMany(static joint => joint.Parts) : [])
                if (part is { IsUnsaved: true, Document: { IsChanged: true } other } && !found.Contains(other)) found.Add(other);
        return found[1..];
    }

    /// <summary>Whether a document is another than its file by a step: the step was done since it was saved, or was saved and is taken back. A document that is closed can still be asked.</summary>
    /// <param name="step">As any of the documents has it that it is one in.</param>
    public static bool IsUnsaved(IJoinsSteps document, object step) => Unsaved.TryGetValue(document, out var joints) && OfStep.TryGetValue(step, out var joint) && joints.Contains(joint);

    /// <summary>Its file has all that the document has.</summary>
    public static void Saved(IJoinsSteps document)
    {
        if (!Unsaved.TryGetValue(document, out var joints)) return;
        foreach (var joint in joints)
            if (joint.Of(document) is { } part) part.IsUnsaved = false;
        joints.Clear();
    }
}
