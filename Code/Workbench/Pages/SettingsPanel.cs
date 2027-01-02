// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Graphics;
using Fluxion.Plugins.Kernel;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Pages;

/// <summary>The settings: a page for each row of the kind, made of the settings that name it. Their fields are those of <see cref="SettingFields"/>.</summary>
public sealed class SettingsPanel : Panel
{
    public const string Id = "fluxion.settings";
    /// <summary>The plugins that come with the program: their pages stand first.</summary>
    private const string OwnPlugin = "fluxion";
    private const int PagePadding = 26, PageTop = 18, RowPadding = 5, StepIn = 26;
    /// <summary>How much lower the words of a name begin than the field beside it, and than the row of colours, which is higher.</summary>
    private const float NameDrop = 1, NameDropByColours = 7;
    private const float ListWidth = 280, PageWidth = 760, NameWidth = 240, ControlWidth = 420, ListRow = 30, LeastRow = 38, WideList = 1000, LeastWithFile = 1300, NarrowList = 200, NarrowName = 150;
    /// <summary>What stands beside a page that takes the room there is, and from which width of the window on.</summary>
    private const float BesideWide = 420, LeastBesideWide = 1240;

    private string _page = "", _wanted = "";
    private bool _forProject;

    private RowObjects<SettingHeadAttribute, Action<PanelUi>> Heads => field ??= new(Shell.Editor);
    private RowObjects<SettingPartAttribute, Action<PanelUi>> Parts => field ??= new(Shell.Editor);
    private RowObjects<SettingAsideAttribute, Action<PanelUi>> Asides => field ??= new(Shell.Editor);

    private SettingStore Store => Shell.Settings;
    private SettingPlace Place => _forProject && Store.Project is not null ? SettingPlace.Project : SettingPlace.User;

    public override string? Save() => _page;

    /// <summary>A command can have keys that count on one page alone.</summary>
    public override IReadOnlyList<string> KeyPlaces => _page.Length > 0 ? [_page] : [];

    /// <summary>What on the page is to be looked at: a setting's id, or whatever a part of the page knows by one.</summary>
    public string? Sought { get; private set; }
    private bool _seeksIt;

    /// <summary>Goes to a page by the whole id of its row.</summary>
    /// <param name="sought">What on it is to be looked at.</param>
    public void Show(string page, string? sought = null)
    {
        (_page, _wanted, Sought, _seeksIt) = (page, "", sought, sought is not null);
        Redraw();
    }

    public override void Draw(PanelUi ui)
    {
        var pages = InTheirPlaces(Shell.Editor.Rows<SettingPageAttribute>().OrderBy(row => row.Order).ToArray());
        if (_page.Length == 0) _page = Tab.State ?? "";
        if (!pages.Any(row => row.Id == _page) && pages.Length > 0) _page = (pages.FirstOrDefault(IsOwn) ?? pages[0]).Id;
        using (ui.Row(gap: 0, fills: true))
        {
            using (ui.Column(ui.Room.X >= WideList ? ListWidth : NarrowList, fills: true)) DrawPages(ui, pages);
            ui.Upright();
            using (ui.Scroll("page"))
            using (ui.Inset(PagePadding, PageTop, PagePadding, PagePadding)) DrawPage(ui, pages);
            // What was found by its name is brought in sight, once, as soon as it is laid out.
            if (_seeksIt && Sought is { } sought) _seeksIt = !(ui.SoughtAt is { } at ? ui.Reveal("page", at) : ui.Reveal("page", sought));
            var isWide = IsWide(pages.FirstOrDefault(row => row.Id == _page));
            if (ui.Room.X < (isWide ? LeastBesideWide : LeastWithFile)) return;
            ui.Upright();
            using (ui.Column(isWide ? BesideWide : ui.Room.X - ListWidth - PageWidth - 2, fills: true))
            using (ui.Inset(PagePadding, PageTop, PagePadding, PagePadding, fills: true))
            using (ui.Column(gap: 12)) DrawAside(ui);
        }
    }

    /// <summary>Each page with those that belong to it after it.</summary>
    private static PluginRow[] InTheirPlaces(PluginRow[] pages)
    {
        var first = pages.Where(row => Above(row, pages) is null).ToArray();
        return [.. first.SelectMany(page => pages.Where(row => Above(row, pages) == page).Prepend(page))];
    }

    private static PluginRow? Above(PluginRow page, PluginRow[] pages) => page.Text("under") is { } under ? pages.FirstOrDefault(row => row.Id == CommandTable.Whole(page, under)) : null;

    /// <summary>Whether a page has all the room now. What is found is listed as on any other.</summary>
    private bool IsWide(PluginRow? page) => page?.Yes("wide") == true && _wanted.Trim().Length == 0;

    private static bool IsOwn(PluginRow row) => row.PluginId == OwnPlugin || row.PluginId.StartsWith(OwnPlugin + ".", StringComparison.Ordinal);

    private void DrawPages(PanelUi ui, PluginRow[] pages)
    {
        using (ui.Inset(12, 10, 12, 12)) ui.Search("find", ref _wanted, Shell.Words["fluxion.settings.search"], height: 28);
        foreach (var page in pages.Where(IsOwn)) PageRow(page);
        if (pages.All(IsOwn)) return;
        using (ui.Inset(14, 16, 14, 6)) ui.Text(Shell.Words["fluxion.settings.from-plugins"], ui.Shades.Quiet, strong: true);
        foreach (var page in pages.Where(row => !IsOwn(row))) PageRow(page);

        void PageRow(PluginRow page)
        {
            using var row = ui.ListRow("page." + page.Id, page.Id == _page && _wanted.Length == 0, ListRow, Above(page, pages) is null ? 14 : 14 + StepIn, 10);
            ui.Icon(page.Icon ?? Icons.Sliders, page.Id == _page ? ui.Shades.Text : null);
            ui.Fitting(page.Title(Shell.Words));
            if (row.Clicked) Show(page.Id);
        }
    }

    private void DrawPage(PanelUi ui, PluginRow[] pages)
    {
        var isFinding = _wanted.Trim().Length > 0;
        var page = isFinding ? null : pages.FirstOrDefault(row => row.Id == _page);
        var all = page?.Text("switch") is { } named ? Store.All.FirstOrDefault(setting => setting.Id == CommandTable.Whole(page, named)) as Setting<bool> : null;
        using (ui.Row(grow: true))
        {
            ui.Title(isFinding ? Shell.Words["fluxion.settings.found"] : page?.Title(Shell.Words) ?? "");
            ui.Spring();
            var isOn = all?.Value == true;
            if (all is not null && ui.Switch("all", ref isOn)) all.Set(isOn, Place);
            if (page is not null) foreach (var head in RowsOf<SettingHeadAttribute>()) DrawBy(ui, Heads, head);
        }
        if (page?.Tip(Shell.Words) is { } about)
        {
            ui.Space(4);
            ui.Paragraph(about);
        }
        ui.Space(8);
        if (Store.Project is not null)
        {
            var place = _forProject ? 1 : 0;
            if (ui.Tabs("place", ref place, Shell.Words["fluxion.settings.for-me"], Shell.Words["fluxion.settings.for-project"])) _forProject = place == 1;
        }
        // Those of no group come first, then the groups in the order of their first settings.
        var shown = Store.All.Where(setting => setting != all).Where(setting => isFinding ? setting.Page.Length > 0 && Fits(setting) : setting.IsOn(_page)).GroupBy(setting => (setting.PluginId, setting.Group))
            .OrderBy(each => each.Key.Group.Length > 0).ThenBy(each => each.Min(setting => setting.Order)).SelectMany(each => each.OrderBy(setting => setting.Order)).ToArray();
        var group = "";
        foreach (var setting in shown)
        {
            if (setting.Group != group && setting.Group.Length > 0)
                using (ui.Inset(0, 14, 0, 4)) ui.Heading(setting.GroupTitle(Shell.Words));
            group = setting.Group;
            DrawSetting(ui, setting);
        }
        var parts = isFinding ? [] : RowsOf<SettingPartAttribute>().ToArray();
        foreach (var part in parts)
        {
            ui.Sought = Sought;
            DrawBy(ui, Parts, part);
            ui.Sought = null;
        }
        if (IsWide(page) && ui.Room.X < LeastBesideWide)
        {
            ui.Space(PageTop);
            DrawAside(ui);
        }
        if (shown.Length + parts.Length == 0) ui.Quiet(Shell.Words["fluxion.shell.nothing-found"]);
        foreach (var problem in Store.Problems)
            using (ui.Row(gap: 8))
            {
                ui.Icon(Icons.WarningTriangle, ui.Shades.Warning);
                ui.Paragraph($"{Path.GetFileName(problem.File)}: {problem.Message}", ui.Shades.Warning);
            }
    }

    /// <summary>What plugins have for the page that is shown.</summary>
    private IEnumerable<PluginRow> RowsOf<T>() where T : RowAttribute => Shell.Editor.Rows<T>().Where(row => CommandTable.Whole(row, row.Text("page") ?? "") == _page).OrderBy(row => row.Order);

    private void DrawBy<T>(PanelUi ui, RowObjects<T, Action<PanelUi>> drawers, PluginRow row) where T : RowAttribute
    {
        if (drawers.Of(row) is not { } draw) return;
        using (ui.Scope(row.Id))
            if (!ui.Guarded(draw, "drawing a part of a page of settings", draw)) DrawFault(ui, row);
    }

    /// <summary>In place of what a plugin should have drawn.</summary>
    private void DrawFault(PanelUi ui, PluginRow row) => ui.Paragraph(Shell.Words.Say("fluxion.shell.left-out", ("plugin", Shell.TitleOfPlugin(row.PluginId))), ui.Shades.Fault);

    private bool Fits(Setting setting) => QuickMatch.Score(_wanted.Trim(), setting.Title) > 0 || setting.Tip is { } tip && tip.Contains(_wanted.Trim(), StringComparison.CurrentCultureIgnoreCase);

    private void DrawSetting(PanelUi ui, Setting setting)
    {
        var isSought = Sought == setting.Id;
        using var row = ui.Opened(new Declaration
        {
            Id = ui.Name(ui.IdOf(setting.Id)), Width = Sizing.Grow(), Height = Sizing.Fit(LeastRow), Padding = Padding.Xy(0, RowPadding), CornerRadius = Corners.All(ui.Shades.SmallRound), BackgroundColor = PanelUi.Of(isSought ? ui.Shades.Raised : default),
        });
        ui.IsOf(setting.Id, $"{Id}#setting/{setting.Id}", setting.Title);
        if (ui.RightClicked(setting.Id)) ui.ShowMenu([
            new(Shell.Words["fluxion.settings.put-back"], () => Store.PutBack(setting, Place)) { Icon = Icons.Reset, Enabled = Store.PlaceOf(setting) == Place },
            new(Shell.Words["fluxion.settings.copy-name"], () => Shell.Clipboard = setting.Id) { Icon = Icons.ClipboardCopy }]);
        using (ui.Column(ui.Room.X >= WideList ? NameWidth : NarrowName, gap: 3))
        {
            // The name stands on the first line of its field, however high that is.
            ui.Space(setting.Id == Looks.AccentSetting ? NameDropByColours : NameDrop);
            ui.Paragraph(setting.Title, ui.Shades.Text);
            var hint = setting.AfterRestart ? Shell.Words["fluxion.settings.after-restart"] : setting.Tip;
            if (hint is not null) ui.Paragraph(hint, size: ui.Shades.SmallTextSize);
        }
        using (ui.Row(gap: 8, width: Math.Min(ControlWidth, ui.Room.X - (ui.Room.X >= WideList ? ListWidth + NameWidth : NarrowList + NarrowName) - PagePadding * 2 - 2)))
        {
            Shell.SettingFields.Draw(ui, setting, Place);
        }
    }

    public override IReadOnlyList<(string Keys, string Does)> Hints =>
        [.. Shell.Keys.Map.Shown(Fluxion.Workbench.Shell.SettingsCommand) is { } keys ? [(KeyHints.Spaced(keys), Shell.Words["fluxion.settings.hint.settings"])] : Array.Empty<(string, string)>(),
            (Shell.Words["fluxion.settings.hint.right-click"], Shell.Words["fluxion.settings.hint.menu"])];

    /// <summary>A value of a setting in the words of its field.</summary>
    private string Shown(Setting setting, JsonNode? value)
    {
        if (value is null) return "";
        if (value.GetValueKind() is JsonValueKind.True or JsonValueKind.False) return Shell.Words[value.GetValue<bool>() ? "fluxion.shell.on" : "fluxion.shell.off"];
        if (value.GetValueKind() == JsonValueKind.Number) return Shell.Written(double.Parse(value.ToJsonString(), CultureInfo.InvariantCulture)) + (setting.Unit is "°" or null ? setting.Unit : " " + setting.Unit);
        var text = value.ToString();
        PluginRow? row = setting.Id == Looks.ThemeSetting ? Shell.Looks.All.FirstOrDefault(each => each.Id == text) : setting.Id == Keys.SetSetting ? Shell.Keys.All.FirstOrDefault(each => each.Id == text) : null;
        return row?.Title(Shell.Words) ?? setting.Choices.FirstOrDefault(choice => choice.Name.Equals(text, StringComparison.OrdinalIgnoreCase))?.Title
            ?? (setting.Id == Fluxion.Workbench.Shell.LanguageSetting ? Shell.SettingFields.Languages.FirstOrDefault(each => each.Id == text).Name : null)
            ?? (text.Length > 0 ? text : Shell.SettingFields.HintOf(setting) ?? Shell.Words["fluxion.settings.nothing"]);
    }

    /// <summary>What a plugin shows beside its page, or how the page is written.</summary>
    private void DrawAside(PanelUi ui)
    {
        if (_wanted.Trim().Length == 0 && RowsOf<SettingAsideAttribute>().FirstOrDefault() is { } row && Asides.Of(row) is not null) DrawBy(ui, Asides, row);
        else DrawFile(ui);
    }

    /// <summary>The page as it stands in the file, what nobody touched faint, and the way back from what was chosen.</summary>
    private void DrawFile(PanelUi ui)
    {
        var all = Store.All.Where(setting => setting.IsOn(_page)).ToArray();
        var changed = all.Where(setting => Store.PlaceOf(setting) == Place).ToArray();
        ui.Heading(Shell.Words["fluxion.settings.as-file"]);
        var file = Place == SettingPlace.Project ? Store.Project : Store.User;
        using (ui.Column(padding: 18, gap: 8, fill: ui.Shades.Well, round: ui.Shades.Round))
        {
            ui.Code("// " + (file is null ? "" : Path.GetFileName(file.Path)), ui.Shades.Off);
            foreach (var setting in all)
                using (ui.Row(gap: 0))
                {
                    var isChosen = changed.Contains(setting);
                    ui.Code($"\"{setting.Id}\": ", isChosen ? ui.Shades.Text : ui.Shades.Off);
                    ui.Code((isChosen ? file?.Values.GetValueOrDefault(setting.Id) : Shell.Looks.OfTheme(setting.Id) is { } ofTheme ? ofTheme : Store.Behind(setting, Place))?.ToJsonString() ?? "\"\"", isChosen ? ui.Shades.AccentText : ui.Shades.Off);
                }
        }
        ui.Paragraph(Shell.Words["fluxion.settings.about-file"]);
        ui.Space(8);
        if (changed.Length == 0) return;
        ui.Heading(Shell.Words["fluxion.settings.changed"]);
        foreach (var setting in changed)
            using (ui.Scope(setting.Id))
            using (ui.Row(ui.Shades.RowHeight, 8))
            {
                ui.Fitting(setting.Title);
                ui.Spring();
                ui.Quiet(Shell.Words.Say("fluxion.settings.was", ("value", Shown(setting, Store.Behind(setting, Place)))));
                if (ui.WordLink("back", Shell.Words["fluxion.settings.put-back"])) Store.PutBack(setting, Place);
            }
    }
}
