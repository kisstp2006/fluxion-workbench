// SPDX-License-Identifier: MIT OR Apache-2.0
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

// What was done in several documents at once is one step: it is taken back in all of them, and done again in all, from whichever a person does it.
public abstract partial class TextDocument<TText>
{
    /// <summary>The steps that are one, each with its document.</summary>
    private sealed record JoinedStep(IReadOnlyList<(TextDocument<TText> Document, Step Step)> All);

    /// <summary>Has the last step of each of these be one with the others, as where one value was given to many files, or was taken out of one and
    /// written into another. One that was closed since is not asked: what it saved stays.</summary>
    public static void JoinLastSteps(IReadOnlyCollection<TextDocument<TText>> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var joined = new JoinedStep([.. documents.Where(document => document._done.Count > 0).Select(document => (document, document._done[^1]))]);
        if (joined.All.Count > 1) foreach (var (_, step) in joined.All) step.Joined = joined;
    }

    /// <summary>The documents in which something was done together with this one since it was saved: what was taken out of one file and written into
    /// another is on the disk in both, or in neither.</summary>
    private IEnumerable<TextDocument<TText>> JoinedSinceSaved()
    {
        var steps = _sinceSaved >= 0 ? _done.TakeLast(_sinceSaved) : _undone.TakeLast(-_sinceSaved);
        return steps.SelectMany(step => step.Joined?.All ?? []).Select(each => each.Document).Where(document => document != this && !document.IsGone && document.IsChanged).Distinct();
    }

    private bool Turn(bool isForth)
    {
        EndOpenEdit();
        if ((isForth ? _undone : _done) is not [.., var step]) return false;
        if (step.Joined is not { } joined) return TurnAlone(isForth);
        var others = joined.All.Where(each => each.Document != this).ToList();
        foreach (var (document, _) in others)
            if (!document.IsGone) document.EndOpenEdit();
        // Taken back where it still can be: whoever has gone on without it keeps what was written there. It is not done again without all of them.
        var able = others.Where(each => !each.Document.IsGone && (isForth ? each.Document._undone : each.Document._done).Contains(each.Step)).ToList();
        if (isForth && able.Count < others.Count)
        {
            Home.Refused(new(others.First(each => !able.Contains(each)).Document.Title, null, isForth));
            return false;
        }
        foreach (var (document, own) in able)
            if ((isForth ? document._undone : document._done)[^1] is var first && first != own)
            {
                Home.Refused(new(document.Title, first.Name, isForth));
                return false;
            }
        if (!TurnAlone(isForth)) return false;
        foreach (var (document, _) in able) document.TurnAlone(isForth);
        return true;
    }
}
