// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>On the class of a <see cref="PluginsPage"/>: one of the pages that the tab <i>Plugins</i> lists at its left. Its name there is the word <c>id.title</c>.
/// <code>[PluginsPage("shop", Icon = "FolderCloud", Group = "add")] public sealed class ShopPage(Shell shell) : PluginsPage { … }</code></summary>
public sealed class PluginsPageAttribute(string id) : RowAttribute(id)
{
    /// <summary>Pages with the same one stand together below its name, which is the word <c>fluxion.plugins.group.</c> with this behind it; those without one come first.</summary>
    public string? Group { get; set; }
}

/// <summary>A page of the tab <i>Plugins</i>: its middle, and at the right what there is to know of the plugin that is picked in it.</summary>
public abstract class PluginsPage : IDisposable
{
    /// <summary>Beside its name in the list; null where it lists nothing that can be counted.</summary>
    public virtual int? Count => null;
    public virtual bool HasAside => false;
    /// <summary>What the keys do in it, for the line at the window's foot.</summary>
    public virtual IReadOnlyList<(string Keys, string Does)> Hints => [];

    public abstract void Draw(PanelUi ui);
    public virtual void DrawAside(PanelUi ui) { }

    /// <summary>Picks a plugin in it.</summary>
    /// <returns>Whether it is listed here.</returns>
    public virtual bool Pick(string plugin) => false;

    public virtual void Dispose() => GC.SuppressFinalize(this);
}

/// <summary>A plugin as the pages of the tab <i>Plugins</i> show it.</summary>
public sealed record PluginTile(string Id, string Name)
{
    /// <summary>Who made it, as it is said beside the name: <c>by Acme</c>.</summary>
    public string By { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Its own picture; <see cref="Icon"/> stands on a colour where it has none.</summary>
    public PictureId Picture { get; init; }
    public string Icon { get; init; } = Icons.GridCirclesAdd;
    /// <summary>It is there, and does nothing now.</summary>
    public bool IsDim { get; init; }
}

/// <summary>The plugins of a page, one below the other under a search, of which one is picked.</summary>
public sealed class PluginList(Shell shell)
{
    private const float SearchHeight = 30, RowHeight = 62, LeftEdge = 16;
    private const int SearchGap = 8;
    private string _wanted = "";
    private bool _shows;

    /// <summary>The id of the one that is picked; null before the first is there.</summary>
    public string? Picked { get; private set; }
    /// <summary>What is looked for, without blanks about it.</summary>
    public string Wanted => _wanted.Trim();

    public void Pick(string id)
    {
        (Picked, _wanted, _shows) = (id, "", true);
        shell.Redraw();
    }

    /// <param name="hint">What the empty search says.</param>
    /// <param name="said">The line below the search.</param>
    /// <param name="tiles">Those that fit what is looked for.</param>
    /// <param name="right">Draws what stands at the right of a row, as its switch.</param>
    /// <param name="beside">Draws what stands beside the search.</param>
    public void Draw(PanelUi ui, string hint, string said, IReadOnlyList<PluginTile> tiles, Action<PanelUi, PluginTile> right, Action<PanelUi>? beside = null)
    {
        if (Picked is null || tiles.All(tile => tile.Id != Picked)) Picked = tiles.FirstOrDefault()?.Id;
        using (ui.Inset((int)LeftEdge, (int)LeftEdge, (int)LeftEdge, SearchGap))
        using (ui.Column(gap: SearchGap))
        {
            using (ui.Row(SearchHeight, SearchGap))
            {
                ui.Search("find", ref _wanted, hint, height: SearchHeight);
                beside?.Invoke(ui);
            }
            ui.Paragraph(said, ui.Shades.Quiet);
        }
        foreach (var index in ui.Rows("rows", tiles.Count, RowHeight))
        {
            var tile = tiles[index];
            using var row = ui.ListRow(tile.Id, tile.Id == Picked, RowHeight, (int)LeftEdge, 14);
            ui.PluginIcon(tile, PluginLook.Small);
            using (ui.Column(gap: 3))
            {
                using (ui.Row(gap: 8))
                {
                    ui.Text(tile.Name, tile.IsDim ? ui.Shades.Off : null, strong: true);
                    ui.Fitting(tile.By, ui.Shades.Quiet);
                }
                ui.Fitting(tile.Description, ui.Shades.Quiet);
            }
            right(ui, tile);
            ui.Space(8);
            if (row.Clicked) Picked = tile.Id;
        }
        if (!_shows || Picked is null) return;
        _shows = false;
        var at = tiles.ToList().FindIndex(tile => tile.Id == Picked);
        if (at >= 0) ui.Reveal("rows", at, RowHeight);
    }

    /// <summary>Picks the one above or below.</summary>
    public void Step(IReadOnlyList<PluginTile> tiles, int by)
    {
        if (tiles.Count == 0) return;
        var at = Math.Clamp(tiles.ToList().FindIndex(tile => tile.Id == Picked) + by, 0, tiles.Count - 1);
        (Picked, _shows) = (tiles[at].Id, true);
        shell.Redraw();
    }
}

/// <summary>How a plugin is drawn, wherever that is.</summary>
public static class PluginLook
{
    /// <summary>The sides of its icon, in a list and above what there is to know of it.</summary>
    public const float Small = 38, Large = 52;
    private const float InnerShare = 0.48f, RoundShare = 0.16f;
    /// <summary>The colours of the theme that plugins without a picture of their own stand on.</summary>
    private static readonly string[] Grounds = ["family.scene", "family.model", "family.animation", "family.picture", "family.material", "family.sound"];

    public static void PluginIcon(this PanelUi ui, PluginTile tile, float side)
    {
        var round = MathF.Round(side * RoundShare);
        if (!tile.Picture.IsNone)
        {
            ui.Picture(tile.Picture, side, side, round, covers: true);
            return;
        }
        // Always the same one for a plugin, on every computer.
        var ground = ui.Shades.Theme[Grounds[tile.Id.Sum(static letter => letter) % Grounds.Length]];
        using (ui.Row(side, 0, fill: tile.IsDim ? Color.Mix(ground, ui.Shades.Panel, 0.6f) : ground, width: side, round: round))
        {
            ui.Spring();
            ui.Icon(tile.Icon, ui.Shades.OnAccent, (int)(side * InnerShare));
            ui.Spring();
        }
    }

    /// <summary>What stands above all that there is to know of one.</summary>
    /// <param name="line">Its version, who made it and under which license.</param>
    public static void PluginHead(this PanelUi ui, PluginTile tile, string line)
    {
        using (ui.Row(gap: 14))
        {
            ui.PluginIcon(tile, Large);
            using (ui.Column(gap: 2))
            {
                ui.Fitting(tile.Name, strong: true, size: TitleSize);
                ui.Fitting(line, ui.Shades.Quiet);
            }
        }
        if (tile.Description.Length > 0) ui.Paragraph(tile.Description);
    }

    private const int TitleSize = 22;

    /// <summary>The question before the code of somebody else runs for the first time.</summary>
    /// <param name="author">Who made it; empty where nobody says.</param>
    /// <param name="button">The button in it that says yes; null where the one below it does.</param>
    /// <param name="more">Draws what else belongs to the question, as that later versions may run too.</param>
    /// <returns>Whether yes was said.</returns>
    public static bool TrustCard(this PanelUi ui, Words words, string author, string? button = null, Action<PanelUi>? more = null)
    {
        using var card = ui.Column(gap: 10, padding: 14, fill: Color.Mix(ui.Shades.Card, ui.Shades.Warning, 0.12f), round: ui.Shades.Round, line: ui.Shades.Warning);
        using (ui.Row(gap: 10))
        {
            ui.Icon(Icons.WarningTriangle, ui.Shades.Warning);
            ui.Text(author.Length > 0 ? words.Say("fluxion.plugins.trust", ("author", author)) : words["fluxion.plugins.trust.nobody"], strong: true);
        }
        ui.Paragraph(words["fluxion.plugins.trust.about"], ui.Shades.Quiet);
        more?.Invoke(ui);
        return button is not null && ui.Button("trust", button, kind: ButtonKind.Main);
    }

    /// <summary>A card of what there is to know, each with its name at the left. Those without words are left out.</summary>
    public static void PluginFacts(this PanelUi ui, params ReadOnlySpan<(string Name, string Words)> facts)
    {
        const float LineHeight = 20;
        using var card = ui.Column(gap: 10, padding: 14, fill: ui.Shades.Card, round: ui.Shades.Round);
        foreach (var (name, words) in facts)
        {
            if (words.Length == 0) continue;
            using var row = ui.Row(LineHeight, 16);
            ui.Text(name);
            ui.Fitting(words, ui.Shades.Quiet, right: true);
        }
    }
}

/// <summary>What there is to know of a plugin that the editor found, in words and drawn. Service.</summary>
public interface IKnownPlugins
{
    /// <returns>Null for one that the editor does not know.</returns>
    PluginTile? TileOf(string id);
    /// <summary>Its version, and who made it.</summary>
    string LineOf(string id);
    /// <summary>Whether it is on, and if not, why.</summary>
    string StateOf(string id);
    /// <summary>What it brings in, as <c>1 panel, 2 commands</c>.</summary>
    string Adds(PluginCard card);
    void DrawSwitch(PanelUi ui, string id);
    /// <summary>What it adds and needs, and where it is not on why, with the buttons that change that.</summary>
    void DrawAbout(PanelUi ui, string id);
}
