// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>Pages of text: how they are read, and that what is drawn of them can be pressed.</summary>
static class MarkdownTests
{
    private const string Toy = "toy", Page = Toy + ".page";
    private const string Text = """
        # A balloon that rises

        The **balloon** has a *script*, `Rise.cs`, whose value `Speed`, is set in the [inspector](panel/inspector). Press <kbd>Ctrl+P</kbd> and 2 * 3 stays as it is,
        as does snake_case_name and \*this\*.

        ## Steps

        1. Drag the picture into the view,
           which goes on here.
        2. Press *Play*.
           - Deeper, with a [page of the web](https://example.org).

        > Nothing is lost: every step can be undone.

        ```csharp
        public float Speed = 2;

        Move(0, Speed);
        ```

        | Field | What it does |
        |---|---|
        | `Speed` | Metres a second \| upwards |
        | `Height` | See [Rise](component/Rise) |

        ![The balloon](balloon.png)

        ---
        """;

    public static void IsRead()
    {
        var text = new MarkdownText(Text);
        Check.Same(text.Title, "A balloon that rises", "the title");
        Check.Same(string.Join(' ', text.Blocks.Select(static block => block.Kind)), "Heading Words Heading Item Item Item Quote Code Table Picture Rule", "the blocks");
        Check.Same(text.Blocks[1].Plain, "The balloon has a script, Rise.cs, whose value Speed, is set in the inspector. Press Ctrl+P and 2 * 3 stays as it is, as does snake_case_name and *this*.", "a paragraph without its marks");
        Check.Same(string.Join(' ', text.Blocks[1].Words.SelectMany(static word => word.Runs).Where(static run => run.Kind != RunKind.Plain).Select(static run => $"{run.Kind}:{run.Words}")),
            "Strong:balloon Slanted:script Code:Rise.cs Code:Speed Link:inspector Key:Ctrl+P", "its marks");
        Check.Same(text.Blocks[1].Words.Single(static word => word.Runs[0].Words == "Speed").Runs.Count, 2, "a comma stays with its word");
        Check.Same(string.Join(' ', text.Blocks.Where(static block => block.Kind == BlockKind.Item).Select(static item => $"{item.Number}/{item.Level}")), "1/0 2/0 /1", "the lists");
        Check.True(text.Blocks[3].Plain.EndsWith("into the view, which goes on here."), "an item goes on in the next line");
        Check.Same(text.Blocks[7].Lines.Count, 3, "code keeps its empty line");
        Check.Same(text.Blocks[8].Rows.Count, 3, "the rows of a table");
        Check.Same(text.Blocks[8].Rows[1][1].Plain, "Metres a second | upwards", "a line in a cell");
        Check.Same(text.Blocks[9].Name, "balloon.png", "the picture");
        const string odd = "a*b_c [x] `q` <z>\n# no";
        foreach (var words in (string[])[odd.Replace('\n', ' '), "# no heading", "- no item", "+ no item", "12. no number", "> no quote", "C# - in short."])
        {
            var block = new MarkdownText(MarkdownText.Escaped(words)).Blocks.Single();
            Check.Same((block.Kind, block.Plain), (BlockKind.Words, words), "words of others have no marks");
        }
        Check.Same(MarkdownText.Escaped("Scripts in C#, e.g. a - b."), "Scripts in C#, e.g. a - b.", "what is no mark where it stands stays as it is");
        Check.Same(new MarkdownText("").Blocks.Count, 0, "a page with nothing");
        Check.Same(new MarkdownText("```\nnever closed").Blocks.Single().Lines.Single(), "never closed", "code that is never closed");
    }

    public static void IsDrawn() => Check.InFolder(folder =>
    {
        var plugins = Path.Combine(folder, "plugins");
        PluginWaysTests.Add(plugins, new()
        {
            Id = Toy, Rows = [new("panel", Page, typeof(PageRoom).FullName!, new Dictionary<string, string> { ["title"] = "Page", ["icon"] = "cube", ["home"] = "Middle" }, null, null)],
        });
        using var shell = new Shell(new ShellOptions
        {
            Title = "Test", Offscreen = true, Software = true, Width = 900, Height = 900, UserFolder = Path.Combine(folder, "user"), Plugins = new() { Folders = [new(plugins, FromSource: true, Ours: true)] },
        });
        var panel = shell.Open(Page)!;
        for (var frame = 0; frame < 3; frame++) shell.Frame();
        Fluxion.RendererCore.UI.Box link;
        using (shell.Ui.Scope(panel.Tab.Key))
        using (shell.Ui.Scope("text"))
        using (shell.Ui.Scope("1"))
            link = shell.Ui.BoxOf("link" + new MarkdownText(Text).Blocks[1].Words.ToList().FindIndex(static word => word.Runs[0].Kind == RunKind.Link) * 256) ?? throw new InvalidOperationException("the link is not drawn");
        shell.PointerMoved(link.X + link.Width / 2, link.Y + link.Height / 2);
        shell.Frame();
        shell.PointerButton(MouseButton.Left, true);
        shell.PointerButton(MouseButton.Left, false);
        for (var frame = 0; frame < 3; frame++) shell.Frame();
        Check.Same(panel.Save(), "panel/inspector", "a link that is pressed");
        using (shell.Ui.Scope(panel.Tab.Key)) Check.True(shell.Ui.GoTo("page", "text", new(Text), "steps") && shell.Ui.GoTo("page", "text", new(Text), null), "a heading of a page is gone to");
        Picture.Of(shell, "markdown");
    });

    public sealed class PageRoom : Panel
    {
        private readonly MarkdownText _text = new(Text);
        private string? _pressed;

        public override string? Save() => _pressed;

        public override void Draw(PanelUi ui)
        {
            using (ui.Scroll("page", padding: 20))
                _pressed = ui.Markdown("text", _text, new()) ?? _pressed;
        }
    }
}
