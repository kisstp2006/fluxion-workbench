// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>What the person wants where another program changed a file that has changes here too.</summary>
public enum OtherChange
{
    /// <summary>Nothing is written and nothing lost: it is asked about again.</summary>
    NotNow,
    /// <summary>What is in the file counts, and what was changed here goes.</summary>
    TakeTheirs,
    /// <summary>What is here counts. It is not saved yet.</summary>
    KeepMine,
    /// <summary>What is here is saved, and what the other wrote stays among the older versions.</summary>
    SaveOver,
}

/// <summary>The one question about a file that another program changed while it is worked on, for every kind of document.</summary>
public static class ChangedOutside
{
    /// <param name="name">What the document is called.</param>
    /// <param name="isSaving">The person wants it saved now, and not only heard of the change.</param>
    public static async Task<OtherChange> Ask(Shell shell, string name, bool isSaving)
    {
        string Word(string id) => shell.Words["fluxion.shell.changed-outside." + id];
        var title = shell.Words.Say("fluxion.shell.changed-outside", ("name", name));
        // What is here has no way back once the other is loaded, so that is not what a mere Enter does.
        var question = isSaving
            ? new Question(title, Word("save-why"), Word("not-now"), Word("take-theirs"), Word("save-over"))
            : new Question(title, Word("why"), Word("keep-mine"), Word("take-theirs")) { IsDanger = true };
        const int First = 0, Theirs = 1, Over = 2;
        return await shell.Ask(question) switch
        {
            Theirs => OtherChange.TakeTheirs,
            Over => OtherChange.SaveOver,
            First when !isSaving => OtherChange.KeepMine,
            _ => OtherChange.NotNow,
        };
    }
}
