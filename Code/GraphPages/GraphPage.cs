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

    private string _sheet = "";

    /// <summary>The sheet that is seen; null while there is none.</summary>
    public GraphCanvas? Canvas { get; private set; }

    /// <summary>Puts a sheet on the page in place of the one before, looked at as it was last.</summary>
    /// <param name="file">The graph's path from the project's folder.</param>
    /// <param name="function">Which of its sheets it is; null for the graph's own.</param>
    protected GraphCanvas PutOut(IGraphHost host, string file, string? function)
    {
        PutAway();
        _sheet = function is null ? file : $"{file}{AssetDatabase.PartSeparator}{function}";
        return Canvas = new(Shell, host, sights.Of(_sheet));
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
        if (Canvas is { Sight.IsKnown: true } canvas) sights.Keep(_sheet, canvas.Sight);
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

    private void DrawCommand(PanelUi ui, string id, string words)
    {
        if (Shell.Commands.Find(id) is { } command && ui.Tool(id, command.Icon, words, enabled: Shell.Commands.StateOf(command).HasFlag(CommandState.CanRun), tip: Shell.TipOf(command))) Shell.Commands.Run(id);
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
