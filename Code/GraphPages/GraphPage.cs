// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Core.Assets;
using Fluxion.Editor.Api;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Graphs;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.GraphPages;

/// <summary>The page of a document that is nodes on sheets, one sheet of it at a time: it looks after the sheet that is seen, and after how it is looked at, and draws the
/// parts of the bar that all kinds of graph have. What stands beside the sheet is up to the kind.</summary>
public abstract class GraphPage(IDocuments documents, GraphSights sights) : DocumentPanel(documents), IShowsGraph
{
    /// <summary>How wide what stands at the left and at the right of the sheet is.</summary>
    public const float LeftWidth = 280, RightWidth = 336;

    private string? _function;

    /// <summary>The path of the graph that is on the page, from the project's folder.</summary>
    public string File { get; private set; } = "";
    /// <summary>The sheet that is seen; null while there is none.</summary>
    public GraphCanvas? Canvas { get; private set; }

    /// <summary>What a sheet of this graph is known by: the function whose it is, or none for the graph's own.</summary>
    private string Sheet => _function is null ? File : $"{File}{AssetDatabase.PartSeparator}{_function}";

    /// <summary>Another graph comes on the page, once that before was put away.</summary>
    /// <param name="file">Its path from the project's folder.</param>
    protected void Begin(string file) => File = file;

    /// <summary>Follows the file of the graph that is on the page, which can be given another name or place while it is open. How its sheets were looked at goes with it.</summary>
    /// <param name="file">Its path by now.</param>
    /// <returns>Whether it is another: all that the page knows by the path is asked for anew then.</returns>
    protected bool FollowFile(string file)
    {
        if (File == file) return false;
        KeepSight();
        sights.Move(File, file);
        File = file;
        return true;
    }

    /// <summary>Puts a sheet on the page in place of the one before, looked at as it was last.</summary>
    /// <param name="function">Which of the graph's sheets it is; null for its own.</param>
    protected GraphCanvas PutOut(IGraphHost host, string? function)
    {
        PutAway();
        _function = function;
        return Canvas = new(Shell, host, sights.Of(Sheet));
    }

    /// <summary>Takes the sheet off the page, and keeps how it was looked at.</summary>
    protected virtual void PutAway()
    {
        if (Canvas is null) return;
        KeepSight();
        Canvas.Dispose();
        Canvas = null;
    }

    /// <summary>Another time the sheet is looked at as it is now.</summary>
    private void KeepSight()
    {
        if (Canvas is { Sight.IsKnown: true } canvas) sights.Keep(Sheet, canvas.Sight);
    }

    public override string? Save()
    {
        KeepSight();
        return base.Save();
    }

    // ---- The bar

    /// <summary>What stands first in the bar: the ways back and forth again, arranging, a comment, and making a function of what is picked.</summary>
    /// <param name="makeFunction">The id of the command that does it.</param>
    protected void DrawActs(PanelUi ui, string makeFunction)
    {
        DrawSteps(ui);
        ui.Divider();
        DrawCommand(ui, GraphCanvas.Commands + "arrange", Shell.Words["fluxion.graph.bar.arrange"]);
        DrawCommand(ui, GraphCanvas.Commands + "group-picked", Shell.Words["fluxion.graph.bar.comment"]);
        DrawCommand(ui, makeFunction, Shell.Words["fluxion.graph.bar.function"]);
        ui.Divider();
    }

    /// <summary>A button of the bar that does what a command does, under words that are short enough for it.</summary>
    protected void DrawCommand(PanelUi ui, string id, string words)
    {
        if (Shell.Commands.Find(id) is not { } command) return;
        var state = Shell.Commands.StateOf(command);
        if (ui.Tool(id, command.Icon, words, on: state.HasFlag(CommandState.Ticked), enabled: state.HasFlag(CommandState.CanRun), tip: Shell.TipOf(command))) Shell.Commands.Run(id);
    }

    /// <summary>The way to the sheet that is seen, from the outermost on.</summary>
    /// <returns>The one that was clicked, which one goes back to; null for none.</returns>
    protected int? DrawLevels(PanelUi ui, IReadOnlyList<string> titles)
    {
        const string LevelId = "level.", Within = "›";
        for (var level = 0; level < titles.Count - 1; level++)
        {
            if (ui.WordLink(LevelId + level.ToString(CultureInfo.InvariantCulture), titles[level], tip: Shell.Words["fluxion.graph.levels.tip"])) return level;
            ui.Quiet(Within);
        }
        ui.Text(titles[^1]);
        return null;
    }
}
