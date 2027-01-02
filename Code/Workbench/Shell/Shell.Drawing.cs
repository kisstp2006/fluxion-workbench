// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Plugins.Kernel;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Timing;
using Command = Fluxion.Workbench.Commands.Command;

namespace Fluxion.Workbench;

public sealed partial class Shell
{
    /// <summary>The menu whose commands stand in the title as buttons, the first of them as the main one: Play.</summary>
    public const string TitleMenu = "fluxion.title";
    private const string SearchId = "title.search", MenusId = "title.menus", ToolsId = "title.tools", ButtonsId = "title.buttons";
    private const float SearchWidth = 400, LeastSearchWidth = 90, WindowButtonWidth = 46, TitleGap = 26, LogoHeight = 20, SearchBeside = 8;
    private const int BodyPadding = 4;
    private const string RunningId = "status.running";
    /// <summary>In seconds: how long work goes on before it is shown, and how often it is drawn at least.</summary>
    private const double RunningShownAfter = 0.3, RunningShownEach = 0.4;
    private const float RunningBarWidth = 90, RunningBarHeight = 4;

    /// <summary>What gives the parts of the line at the foot, by their rows; null for one that failed.</summary>
    private readonly Dictionary<string, Func<StatusWord?>?> _status = [];
    private readonly Dictionary<string, Func<StatusHints?>?> _hints = [];
    private readonly Dictionary<string, Action<PanelUi>?> _titleParts = [];
    private readonly Dictionary<string, Func<IReadOnlyList<MenuItem>>?> _menuItems = [];

    /// <summary>The program's sign at the left of the title; its name where there is none.</summary>
    public PictureId Logo { get; set; }

    /// <summary>All of the window.</summary>
    private void Draw(PanelUi ui)
    {
        ui.IsBehind = _dialog is not null || _quick is not null;
        _pictures.Clear();
        _drawsOwn.Clear();
        _drawingsAt.Clear();
        using (ui.Opened(new Declaration { Direction = Direction.TopToBottom, Width = Sizing.Grow(), Height = Sizing.Grow() }))
        {
            using (Times.Of(TimedKind.Window, WindowTimes.Title)) DrawTitle(ui);
            if (Banner is { } banner) DrawBanner(ui, banner);
            DrawDocks(ui);
            ui.DrawnTab = null;
            using (Times.Of(TimedKind.Window, WindowTimes.Foot)) DrawStatus(ui);
        }
        DrawRing(ui);
        using var over = Times.Of(TimedKind.Window, WindowTimes.Over);
        // What these show and do is others': where it throws, what it had opened is closed, and it is told.
        ui.IsBehind = _dialog is not null;
        Part(DrawQuickList);
        ui.IsBehind = false;
        Part(DrawDialog);
        DrawNotices(ui);
        if (_menuToOpen is { } menu)
        {
            _menuToOpen = null;
            ui.ShowMenu(MenuOf(menu));
        }
        Part(static ui => ui.DrawMenu());
        ui.DrawCarried();
        ui.DrawTip();

        void Part(Action<PanelUi> draw)
        {
            var (depth, scope) = (ui.Depth, ui.ScopeNow);
            Safely(() => draw(ui));
            ui.CloseTo(depth, scope);
        }
    }

    private static void DrawBanner(PanelUi ui, Banner banner)
    {
        const int Edge = 14;
        using var scope = ui.Scope("banner");
        using var bar = ui.Row(Banner.Height, 10, Edge, Color.Mix(ui.Shades.Window, ui.Shades.Warning, 0.18f), grow: true);
        ui.Icon(banner.Icon, ui.Shades.Warning);
        ui.Fitting(banner.Words);
        ui.Spring();
        if (banner.Title is { } title && ui.Button("end", title)) banner.Run?.Invoke();
    }

    private void DrawTitle(PanelUi ui)
    {
        using var title = ui.Row(ui.Shades.TitleHeight, 0);
        if (IsAtFrontPage)
        {
            ui.Spring();
            DrawWindowButtons(ui);
            return;
        }
        _isTitleTight = IsTitleTight();
        using (ui.Row(gap: 0))
        {
            ui.Space(10);
            if (!Logo.IsNone && Pictures.SizeOf(Logo) is { Height: > 0 } size) ui.Picture(Logo, LogoHeight * size.Width / size.Height, LogoHeight);
            else ui.Text(_options.Title, strong: true);
            ui.Space(6);
            using (ui.Opened(new Declaration { Id = ui.Name(ui.IdOf(MenusId)), AlignY = AlignY.CenterY })) DrawMenuBar(ui);
            using (ui.Opened(new Declaration { Id = ui.Name(ui.IdOf(ToolsId)), AlignY = AlignY.CenterY, Gap = 4 }))
            {
                var isFirst = true;
                foreach (var tool in Menus.Of(TitleMenu, Editor, Commands, Words))
                {
                    if (IsHidden(tool)) continue;
                    if (isFirst) ui.Space(TitleGap);
                    DrawTitleTool(ui, tool, isFirst);
                    isFirst = false;
                }
                foreach (var row in Editor.Rows<TitlePartAttribute>()) DrawTitlePart(ui, row);
            }
        }
        ui.Space(SearchBeside);
        DrawSearch(ui);
        using (ui.Row(gap: 0, right: true))
        {
            ui.Space(14);
            if (Subtitle is { } subtitle) ui.Fitting(subtitle, ui.Shades.Quiet, right: true);
            ui.Space(14);
            DrawWindowButtons(ui);
        }
    }

    private void DrawTitlePart(PanelUi ui, PluginRow row)
    {
        if (!_titleParts.TryGetValue(row.Id, out var part)) _titleParts[row.Id] = part = Editor.Make<Action<PanelUi>>(row);
        var (depth, scope) = (ui.Depth, ui.ScopeNow);
        try
        {
            part?.Invoke(ui);
        }
        catch (Exception fault)
        {
            // One that fails is drawn no more, and what it had opened is closed.
            ui.CloseTo(depth, scope);
            _titleParts[row.Id] = null;
            Failed(fault);
        }
    }

    private void DrawWindowButtons(PanelUi ui)
    {
        using var buttons = ui.Opened(new Declaration { Id = ui.Name(ui.IdOf(ButtonsId)) });
        if (WindowButton(ui, "least", Icons.Minus)) _window?.Iconify();
        if (WindowButton(ui, "most", _window is { IsMaximized: true } ? Icons.WindowContent : Icons.Window) && _window is { } window)
        {
            if (window.IsMaximized) window.Restore();
            else window.Maximize();
        }
        if (WindowButton(ui, "close", Icons.Cross, isClose: true)) Close();
    }

    /// <summary>Which way the keys go in the bar: 1 opens the next of its menus, or the first where none is open.</summary>
    private int _barStep;

    private void DrawMenuBar(PanelUi ui)
    {
        MenuEntry[] menus = [.. Menus.Of(Menus.Bar, Editor, Commands, Words).Where(menu => !IsHidden(menu))];
        if (_barStep != 0 && menus.Length > 0)
        {
            var next = (Array.FindIndex(menus, menu => ui.HasMenu(menu.Id)) + _barStep + menus.Length) % menus.Length;
            _barStep = 0;
            ui.ShowMenu(ItemsOf(menus[next].Entries), menus[next].Id, MenusOwner);
            ui.MarkFirst();
        }
        foreach (var menu in menus) DrawMenuWord(ui, menu);
    }

    private void DrawMenuWord(PanelUi ui, MenuEntry menu)
    {
        var number = ui.IdOf(menu.Id);
        var isOpen = ui.HasMenu(menu.Id);
        ui.IsOf(number, menu.Id, menu.Title);
        // While one is open, the pointer goes from one to the next.
        if (ui.Clicks(number) || ui.IsMenuFrom(MenusOwner) && !isOpen && ui.IsOver(number) && ui.PointerMoved)
        {
            if (isOpen) ui.CloseMenu();
            else ui.ShowMenu(ItemsOf(menu.Entries), menu.Id, MenusOwner);
        }
        // In a small window the search has less room, and a menu keeps its whole name.
        using (ui.Opened(new Declaration
        {
            Id = ui.Name(number), Width = Sizing.Fit(WidthOf(menu.Title) + 2 * MenuPadding), Height = Sizing.Fixed(ui.Shades.RowHeight), Padding = Padding.Xy(MenuPadding, 0), AlignY = AlignY.CenterY, Capture = true, PreserveFocus = true, CornerRadius = Corners.All(ui.Shades.FieldRound),
            BackgroundColor = PanelUi.Of(isOpen || ui.IsOver(number) ? ui.Shades.Hover : default),
        })) ui.Text(menu.Title, isOpen || ui.IsOver(number) ? ui.Shades.Text : ui.Shades.Quiet);
    }

    /// <summary>What the first tool has beside its words: its icon and what is around.</summary>
    private const int MainToolBeside = 48;

    /// <summary>Whether the window has no room for every word of the title: the tools stand as signs then, and the search says it short.</summary>
    private bool IsTitleTight()
    {
        const float BesideTheSearch = 100, LogoAndButtons = 250;
        return _width / Scale < LogoAndButtons + BesideTheSearch + WidthOf(Words["fluxion.shell.find"]) + WidthOf(Subtitle ?? "")
            + Menus.Of(Menus.Bar, Editor, Commands, Words).Where(menu => !IsHidden(menu)).Sum(menu => WidthOf(menu.Title) + 2 * MenuPadding)
            + Menus.Of(TitleMenu, Editor, Commands, Words).Where(tool => !IsHidden(tool)).Sum(tool => WidthOf(tool.Title) + MainToolBeside);
    }

    private const int MenuPadding = 10;
    /// <summary>What <see cref="IsTitleTight"/> said for this frame, which each tool of the title goes by.</summary>
    private bool _isTitleTight;

    /// <summary>How wide words are drawn, where no window is too small for them.</summary>
    private float WidthOf(string words, int face = PanelUi.PlainFont) => _ui.WidthOf(words, strong: face == PanelUi.StrongFont);

    private const string MenusOwner = "bar";

    private void DrawTitleTool(PanelUi ui, MenuEntry tool, bool isMain)
    {
        ui.IsOf(tool.Id, tool.Id, tool.Title);
        if (tool.Command is not { } command)
        {
            if (ui.Mark(tool.Id, Icons.ChevronDown, ui.Shades.Off, tool.Title, 14)) ui.ShowMenu(ItemsOf(tool.Entries), tool.Id);
            return;
        }
        var state = Commands.StateOf(command);
        // The first is what is pressed most: its words stay whole in a small window. A sign says more than what is left of a cut word.
        var isAlone = state.HasFlag(CommandState.IconAlone) || !isMain && tool.Icon is not null && _isTitleTight;
        using var room = ui.Opened(new Declaration { Width = Sizing.Fit(isMain ? WidthOf(tool.Title, PanelUi.StrongFont) + MainToolBeside : 0) });
        if (ui.Tool(tool.Id, tool.Icon, isAlone ? null : tool.Title, on: state.HasFlag(CommandState.Ticked), raised: isAlone, enabled: state.HasFlag(CommandState.CanRun), tip: TipOf(command), main: isMain)) Commands.Run(command.Id);
    }

    private static readonly Declaration SearchRoom = new() { Width = Sizing.Grow(), Height = Sizing.Grow(), AlignX = AlignX.CenterX, AlignY = AlignY.CenterY };

    private void DrawSearch(PanelUi ui)
    {
        var number = ui.IdOf(SearchId);
        if (ui.Clicks(number)) OpenQuickList();
        using (ui.Opened(SearchRoom with { Width = new Sizing { Kind = SizingKind.GrowKind, Min = LeastSearchWidth, Max = SearchWidth } }))
        using (ui.Opened(new Declaration
        {
            Id = ui.Name(number), Width = Sizing.Grow(), Height = Sizing.Fixed(ui.Shades.RowHeight), Padding = Padding.Xy(8, 0), Gap = 8, AlignY = AlignY.CenterY, CornerRadius = Corners.All(ui.Shades.FieldRound), Capture = true, Cursor = Cursor.Ibeam,
            BackgroundColor = PanelUi.Of(ui.IsOver(number) ? ui.Shades.Raised : ui.Shades.Panel), Border = ui.EdgeOf(true),
        }))
        {
            ui.Icon(Icons.Search);
            ui.Fitting(Words[_isTitleTight ? "fluxion.shell.find-short" : "fluxion.shell.find"], ui.Shades.Quiet);
            if (Keys.Map.Shown(FindCommand) is { } keys) ui.Badge(keys.Replace('+', ' '));
        }
    }

    private bool WindowButton(PanelUi ui, string id, string icon, bool isClose = false)
    {
        var number = ui.IdOf("window." + id);
        var clicked = ui.Clicks(number);
        var isOver = ui.IsOver(number);
        using (ui.Opened(new Declaration
        {
            Id = ui.Name(number), Width = Sizing.Fixed(WindowButtonWidth), Height = Sizing.Fixed(ui.Shades.TitleHeight), AlignX = AlignX.CenterX, AlignY = AlignY.CenterY, Capture = true,
            BackgroundColor = PanelUi.Of(!isOver ? default : isClose ? ui.Shades.Fault : ui.Shades.Hover),
        })) ui.Icon(icon, isOver && isClose ? ui.Shades.Window : isOver ? ui.Shades.Text : ui.Shades.Quiet);
        return clicked;
    }

    /// <summary>Whether a pixel is in the title and on nothing of it.</summary>
    private bool IsTitleAt(int x, int y)
    {
        if (y >= _ui.Shades.TitleHeight * Scale) return false;
        var place = new Vector2(x, y) / Scale;
        return !On(MenusId) && !On(ToolsId) && !On(SearchId) && !On(ButtonsId);

        bool On(string id) => _ui.BoxOf(id) is { } box && place.X >= box.X && place.X < box.X + box.Width;
    }

    // ---- Menus of commands

    /// <summary>The entries of a menu that plugins add to, by its whole id, for a menu of a panel.</summary>
    public IReadOnlyList<MenuItem> MenuOf(string menu) => ItemsOf(Menus.Of(menu, Editor, Commands, Words));

    /// <summary>Opens such a menu at the pointer, whatever is under that.</summary>
    public void OpenMenu(string menu)
    {
        _menuToOpen = menu;
        Redraw();
    }
    private string? _menuToOpen;

    /// <summary>A menu in which nothing can be seen is not seen either.</summary>
    private bool IsHidden(MenuEntry entry) => entry.Made is { } made ? MadeBy(made).Count == 0 : entry.Command is { } command ? Commands.StateOf(InFront(command)).HasFlag(CommandState.Hidden) : Commands.IsMenuHidden(entry.Id) || entry.Entries.Count > 0 && entry.Entries.All(IsHidden);

    private IReadOnlyList<MenuItem> ItemsOf(IReadOnlyList<MenuEntry> entries)
    {
        var (items, startsGroup) = (new List<MenuItem>(), false);
        foreach (var entry in entries)
        {
            // The line of a group whose first entry is hidden stands above the next one that is seen.
            startsGroup |= entry.StartsGroup;
            if (entry.Made is { } row)
            {
                foreach (var made in MadeBy(row))
                {
                    items.Add(made with { StartsGroup = made.StartsGroup || startsGroup && items.Count > 0 });
                    startsGroup = false;
                }
                continue;
            }
            if (IsHidden(entry)) continue;
            items.Add(ItemOf(entry, startsGroup && items.Count > 0));
            startsGroup = false;
        }
        return items;
    }

    /// <summary>What a plugin has in a menu now; nothing any more once it has failed.</summary>
    private IReadOnlyList<MenuItem> MadeBy(PluginRow row)
    {
        if (!_menuItems.TryGetValue(row.Id, out var make)) _menuItems[row.Id] = make = Editor.Make<Func<IReadOnlyList<MenuItem>>>(row);
        try
        {
            return make?.Invoke() ?? [];
        }
        catch (Exception fault)
        {
            _menuItems[row.Id] = null;
            Failed(fault);
            return [];
        }
    }

    private MenuItem ItemOf(MenuEntry entry, bool starts)
    {
        var command = entry.Command is { } named ? InFront(named) : null;
        var state = command is null ? CommandState.CanRun : Commands.StateOf(command);
        return new MenuItem(command == entry.Command ? entry.Title : command!.Title, command is null ? null : () => Commands.Run(command.Id))
        {
            Icon = entry.Icon, Keys = command is null ? null : Keys.Map.Shown(command.Id), Enabled = state.HasFlag(CommandState.CanRun), Ticked = state.HasFlag(CommandState.Ticked),
            StartsGroup = starts, Entries = ItemsOf(entry.Entries), Of = entry.Id,
        };
    }

    /// <summary>What does the act of a command in the panel in front: deleting is of files while these are, and of things in a view.</summary>
    private Command InFront(Command command) => Commands.For(command, KeyPlacesNow);

    /// <summary>The hints of a panel from one text of its words, in which commands are named in place of their keys (<see cref="KeyHints"/>).</summary>
    public IReadOnlyList<(string Keys, string Does)> HintsIn(string words) => KeyHints.In(words, Keys.Map);

    /// <summary>What a command's button says when the pointer rests on it, with its keys.</summary>
    public string TipOf(Command command) => Keys.Map.Shown(command.Id) is { } keys ? $"{command.Tip ?? command.Title}  ({keys})" : command.Tip ?? command.Title;

    // ---- The line at the foot

    private void DrawStatus(PanelUi ui)
    {
        using var line = ui.Row(ui.Shades.StatusHeight, 14, 10);
        var hints = HintsNow();
        if (hints.Title.Length > 0)
            using (ui.Row(grow: false))
            {
                ui.Icon(hints.Icon, ui.Shades.Accent, 14);
                ui.Text(hints.Title, ui.Shades.Accent, strong: true, size: ui.Shades.SmallTextSize);
            }
        foreach (var (keys, does) in hints.Hints)
            using (ui.Row(grow: false))
            {
                ui.Text(keys, strong: true, size: ui.Shades.SmallTextSize);
                ui.Text(does, ui.Shades.Quiet, size: ui.Shades.SmallTextSize);
            }
        foreach (var row in Editor.Rows<StatusAttribute>().Where(row => !row.Yes("atRight"))) DrawStatusPart(ui, row);
        ui.Spring();
        DrawRunning(ui);
        foreach (var row in Editor.Rows<StatusAttribute>().Where(row => row.Yes("atRight"))) DrawStatusPart(ui, row);
    }

    /// <summary>What the keys do now: for what goes on, else in the panel at front.</summary>
    private StatusHints HintsNow()
    {
        foreach (var row in Editor.Rows<HintsAttribute>())
        {
            if (!_hints.TryGetValue(row.Id, out var ask)) _hints[row.Id] = ask = Editor.Make<Func<StatusHints?>>(row);
            try
            {
                if (ask?.Invoke() is { } now) return now;
            }
            catch (Exception fault)
            {
                _hints[row.Id] = null;
                Failed(fault);
            }
        }
        IReadOnlyList<(string Keys, string Does)> hints = [];
        Guarded(PanelAtFront, panel => (hints = panel.Hints).Count > 0);
        return new("", null, hints);
    }

    /// <summary>What goes on beside the window: the oldest, and the others in a list that opens over it.</summary>
    private void DrawRunning(PanelUi ui)
    {
        if (Running.All.Count == 0) return;
        // What is over at once is not worth a flicker.
        var shown = Running.All.Where(item => ui.Now - item.Began >= RunningShownAfter).ToArray();
        // What is told soon after something else asks for no frame, and is seen with the next one. While nothing is told the window sleeps.
        if (shown.Length < Running.All.Count || Array.Exists(shown, static item => item.Drawn != item.Progress)) ui.Wake(RunningShownEach);
        foreach (var item in shown) item.Drawn = item.Progress;
        if (shown.Length == 0) return;
        using (ui.Row(grow: false, gap: 8)) DrawRunning(ui, shown[0], 0);
        if (shown.Length == 1) return;
        using (ui.Row(grow: false))
            if (ui.WordLink(RunningId, $"+{shown.Length - 1}")) ui.TogglePopup(RunningId);
        using var box = ui.Popup(RunningId, 0, 10);
        if (box is null) return;
        for (var index = 0; index < shown.Length; index++)
            using (ui.Row(ui.Shades.RowHeight, 8)) DrawRunning(ui, shown[index], index + 1);
    }

    private void DrawRunning(PanelUi ui, WorkItem item, int place)
    {
        var small = ui.Shades.SmallTextSize;
        var (part, what) = item.Progress;
        ui.Text(item.IsStopping ? Words.Say("fluxion.shell.stopping", ("what", item.Title)) : item.Title, ui.Shades.Quiet, size: small);
        if (!string.IsNullOrEmpty(what) && !item.IsStopping) ui.Text(what, ui.Shades.Off, size: small);
        if (part >= 0)
        {
            part = Math.Min(part, 1);
            ui.Progress(part, RunningBarWidth, RunningBarHeight);
            ui.Text($"{(int)(part * 100)} %", ui.Shades.Quiet, size: small);
        }
        if (item.CanStop && !item.IsStopping && ui.Mark($"running.stop.{place}", Icons.Cross, ui.Shades.Quiet, Words["fluxion.shell.stop"], 14)) item.Stop();
    }

    private void DrawStatusPart(PanelUi ui, PluginRow row)
    {
        if (!_status.TryGetValue(row.Id, out var ask)) _status[row.Id] = ask = StatusOf(row);
        StatusWord? word = null;
        try { word = ask?.Invoke(); }
        catch (Exception fault)
        {
            _status[row.Id] = null;
            Failed(fault);
        }
        if (word is not { Text: { Length: > 0 } text }) return;
        var number = ui.IdOf(row.Id);
        ui.IsOf(number, row.Id, text);
        var command = row.Text("command");
        var ink = word.InkOf(ui.Shades);
        if (command is not null && ui.Clicks(number)) Commands.Run(CommandTable.Whole(row, command));
        using (ui.Opened(new Declaration { Id = ui.Name(number), Gap = 6, AlignY = AlignY.CenterY, Capture = true, Cursor = command is null ? (byte)Cursor.Arrow : (byte)Cursor.PointingHand }))
        {
            if ((word.Icon ?? row.Icon) is { } icon) ui.Icon(icon, ink, 14);
            ui.Text(text, command is not null && ui.IsOver(number) ? ui.Shades.Text : ink ?? ui.Shades.Quiet, size: ui.Shades.SmallTextSize);
        }
        ui.TipOf(number, row.Tip(Words));
    }

    private Func<StatusWord?>? StatusOf(PluginRow row)
    {
        if (row.Yes("toned")) return Editor.Make<Func<StatusWord?>>(row);
        return Editor.Make<Func<string?>>(row) is { } ask ? () => ask() is { } text ? new(text) : null : null;
    }
}
