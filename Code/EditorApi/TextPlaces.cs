// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>The places in files that lines, problems and uses are about.
/// <code>if (ui.WordLink("place", TextPlaces.NameOf(place))) TextPlaces.Show(editor, shell, place);</code></summary>
public static class TextPlaces
{
    public static string NameOf(TextPlace place) => place.Line > 0 ? $"{Path.GetFileName(place.File)}:{place.Line}" : Path.GetFileName(place.File);

    /// <summary>Shows one in the person's editor for code. While no plugin has that, this editor may show the file itself, and else the person is told what is missing.</summary>
    public static async void Show(IEditorContext editor, Shell shell, TextPlace place)
    {
        if (editor.FindService<ICodeEditor>() is { } codeEditor) codeEditor.Open(place);
        else if (editor.FindService<IDocuments>() is not { } documents || !await documents.ShowAsync(place))
            shell.NotifyWithout<ICodeEditor>(shell.Words.Say("fluxion.shell.not-shown", ("file", NameOf(place))));
    }
}
