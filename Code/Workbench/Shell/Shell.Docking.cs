// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Plugins.Kernel;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Timing;

namespace Fluxion.Workbench;

public sealed partial class Shell
{
    private const int LeastPanelWidth = 180, LeastPanelHeight = 90;
    private const float LeastTabWidth = 60, MostActiveTabWidth = 240, PreviewStrength = 0.22f;
    /// <summary>What a tab has at the left and the right of what stands in it, between its icon and its title, and between two tabs.</summary>
    private const int TabLeft = 9, TabRight = 12, TabGap = 7, BetweenTabs = 2;

    private readonly Dictionary<DockTab, OpenPanel> _panels = [];
    /// <summary>Panels of the program itself, which no plugin gives.</summary>
    private readonly Dictionary<string, (string Icon, Func<Panel> Make, bool FillsWindow)> _ownPanels = [];
    private DockArrangement? _arrangement;
    /// <summary>The layout became another since it was arranged.</summary>
    private bool _arrangementIsOld;
    private Panel? _focused;
    /// <summary>The gap that is dragged, and where in it the pointer took hold.</summary>
    private (DockSplit Split, int Index, float Grip)? _divider;
    /// <summary>Seconds that something is carried over a tab until its panel comes to the front, how often that is looked at, and how long it may have been elsewhere meanwhile.</summary>
    private const double ForwardAfter = 0.5, ForwardStep = 0.1, LongestStop = 0.3;
    private (DockTab? Tab, double Since, double Last) _carriedOver;
    /// <summary>What was closed, the last on top, to be opened again.</summary>
    private readonly Stack<(string Panel, string? State)> _closed = [];

    /// <summary>A panel that is there, or why it is not.</summary>
    private sealed class OpenPanel
    {
        public Panel? Panel { get; set; }
        /// <summary>What it threw, as text: the exception would keep its plugin's code in memory.</summary>
        public string? Fault { get; set; }
        /// <summary>Where it was drawn last.</summary>
        public (PixelBox Box, bool HidesTabs, float Scale) Place { get; set; }
    }

    /// <summary>The panel that was used last, to which keys go.</summary>
    public Panel? PanelAtFront => StackAlone is { Active: { } alone } ? _panels.GetValueOrDefault(alone)?.Panel : _focused is { } focused && focused.Tab.IsActive && _panels.ContainsKey(focused.Tab) ? focused
        : Layout.Stacks.OrderByDescending(stack => stack.Home == DockHome.Middle).FirstOrDefault(stack => stack.Active is not null)?.Active is { } first ? _panels.GetValueOrDefault(first)?.Panel : null;

    /// <summary>All panels that were seen and are still open.</summary>
    public IEnumerable<Panel> Panels => _panels.Values.Select(open => open.Panel).OfType<Panel>();

    /// <summary>Whether a panel of this id is to be seen: it is open, and the one in front among its tabs.</summary>
    public bool IsShown(string panel) => Panels.Any(open => open.Tab.Panel == panel && open.Tab.IsActive);

    /// <summary>Adds a panel of the program itself. Its title is the word <c>id.title</c>.</summary>
    /// <param name="fillsWindow">It is a page as wide as the window: while it is in front the other stacks are not seen.</param>
    public void AddPanel(string id, string icon, Func<Panel> make, bool fillsWindow = false) => _ownPanels[id] = (icon, make, fillsWindow);

    /// <summary>Opens a panel where its row says it first stands, or goes to it where it is open.</summary>
    /// <param name="panel">The whole id of its row.</param>
    /// <param name="another">Opens one more of a kind that may be open more than once.</param>
    /// <param name="state">What it is to show, kept as <see cref="DockTab.State"/>.</param>
    /// <param name="goesThere">Whether the keys are the panel's from now on; else the one that is worked in keeps them.</param>
    /// <returns>The panel; null where nobody gives it or it could not be made.</returns>
    public Panel? Open(string panel, bool another = false, string? state = null, bool goesThere = true)
    {
        var tab = TabFor(panel, another, state);
        MakeSeen(tab);
        var made = PanelOf(tab).Panel;
        if (goesThere) _focused = made ?? _focused;
        Redraw();
        return made;
    }

    /// <summary>Opens one more of a kind of panel behind the one that is seen in its stack, which goes on as if nothing were. Its tab says at once whether something in it is not saved.</summary>
    /// <returns>Its tab. Where it has the stack for itself it is seen at once.</returns>
    public DockTab OpenBehind(string panel, string? state = null)
    {
        var seen = Layout.Stacks.Select(static stack => stack.Active).OfType<DockTab>().ToArray();
        var tab = TabFor(panel, another: true, state);
        if (seen.FirstOrDefault(front => front.Stack == tab.Stack) is { } before) Layout.Activate(before);
        PanelOf(tab);
        Redraw();
        return tab;
    }

    private DockTab TabFor(string panel, bool another, string? state)
    {
        var row = Editor.FindRow(panel);
        var tab = Layout.Open(PanelPlace(panel), row?.Choice("home", DockHome.Middle) ?? DockHome.Middle, another && row?.Yes("several") == true, row?.Text("below") is { } below ? PanelPlace(below) : null, row?.Yes("apart") == true);
        if (state is not null) tab.State = state;
        _besideOthers.Remove(tab);
        return tab;
    }

    /// <summary>Goes to a panel that is open: it comes forward in its stack, and the keys are its from now on.</summary>
    public void GoTo(DockTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        Layout.Activate(tab);
        MakeSeen(tab);
        _focused = PanelOf(tab).Panel ?? _focused;
        Redraw();
    }

    public void CloseTab(DockTab tab)
    {
        // Whoever closes one may ask twice before it is gone.
        if (!Layout.Tabs.Contains(tab)) return;
        if (_focused?.Tab == tab) EndTyping();
        // One that nobody looked at yet may have something to ask as well.
        var open = PanelOf(tab);
        if (Guarded(open.Panel, static each => !each.MayClose())) return;
        KeepState(open.Panel);
        _closed.Push((tab.Panel, tab.State));
        Layout.Close(tab);
        _besideOthers.Remove(tab);
        if (_panels.Remove(tab)) Dispose(open);
    }

    private void CloseTabAtPointer()
    {
        foreach (var tab in Layout.Tabs)
            if (_ui.IsWithin(_ui.IdOf(TabId(tab))))
            {
                CloseTab(tab);
                return;
            }
    }

    /// <summary>Lets go of all panels, or of one plugin's; those still in the layout are made anew when they are next seen.</summary>
    private void DropPanels(string? of)
    {
        _status.Clear();
        _hints.Clear();
        _menuItems.Clear();
        foreach (var (tab, open) in _panels.ToArray())
        {
            if (of is not null && !tab.Panel.StartsWith(of + ".", StringComparison.Ordinal)) continue;
            KeepState(open.Panel);
            _panels.Remove(tab);
            Dispose(open);
        }
        _focused = null;
    }

    private void Dispose(OpenPanel open)
    {
        if (open.Panel is { } gone) _pictures.Remove(gone);
        try { open.Panel?.Dispose(); }
        catch (Exception fault) { Failed(fault); }
        if (_focused == open.Panel) _focused = null;
        if (_pressedPanel == open.Panel)
        {
            _pressedPanel = null;
            _taken.Clear();
        }
        foreach (var (key, panel) in _keysOf)
            if (panel == open.Panel) _keysOf.Remove(key);
    }

    private OpenPanel PanelOf(DockTab tab)
    {
        if (_panels.TryGetValue(tab, out var open)) return open;
        _panels[tab] = open = new();
        var row = Editor.FindRow(tab.Panel);
        if (_ownPanels.TryGetValue(tab.Panel, out var own))
            try { open.Panel = own.Make(); }
            catch (Exception fault) { open.Fault = fault.Message; }
        else if (row is not null) open.Panel = Editor.Make<Panel>(row);
        if (open.Panel is { } panel) (panel.Tab, panel.Shell) = (tab, this);
        else if (row is not null) open.Fault = Plugins.Problems.LastOrDefault(problem => problem.PluginId == row.PluginId)?.Fault.Message ?? "";
        return open;
    }

    /// <summary>Asks a panel something. What it throws is shown in its place.</summary>
    private bool Guarded(Panel? panel, Func<Panel, bool> ask)
    {
        if (panel is null) return false;
        try { return ask(panel); }
        catch (Exception fault) when (!StoppedCard.IsWhy(fault))
        {
            Note(fault, "answering in a panel");
            if (_panels.TryGetValue(panel.Tab, out var open)) open.Fault = fault.Message;
            Redraw();
            return false;
        }
    }

    /// <summary>What a panel draws by itself threw: that stands in its place, as where the panel itself does.</summary>
    private void FailedToDraw(DockTab? tab, Exception fault)
    {
        if (tab is null || !_panels.TryGetValue(tab, out var open))
        {
            Failed(fault);
            return;
        }
        Note(fault, "drawing a part of a panel by itself");
        open.Fault = fault.Message;
        Redraw();
    }

    private Panel? PanelAtPointer()
    {
        if (_dialog is not null || _quick is not null || _ui.IsMenuOpen || _ui.IsPopupOpen) return null;
        foreach (var (tab, open) in _panels)
            if (tab.IsActive && open is { Panel: { } panel, Fault: null } && _ui.IsWithin(_ui.IdOf(BodyId(tab)))) return panel;
        return null;
    }

    private static string TabId(DockTab tab) => "tab." + tab.Key;
    private static string BodyId(DockTab tab) => "panel." + tab.Key;

    // ---- Drawing

    private void DrawDocks(PanelUi ui)
    {
        var (gap, padding) = ((int)MathF.Round(BodyPadding * Scale), (int)MathF.Round(BodyPadding * Scale));
        // Each is rounded by itself, as the layout does it.
        var (top, bottom) = ((int)MathF.Round(ui.Shades.TitleHeight * Scale), (int)MathF.Round(ui.Shades.StatusHeight * Scale));
        if (Banner is not null) top += (int)MathF.Round(Banner.Height * Scale);
        var area = new PixelBox(padding, top, Math.Max(1, (int)_width - padding * 2), Math.Max(1, (int)_height - top - bottom));
        var sizes = new DockSizes(gap, (int)(LeastPanelWidth * Scale), (int)(LeastPanelHeight * Scale));
        _arrangement = new(Layout, area, sizes);
        if (StackAlone is { } alone)
        {
            _arrangementIsOld = false;
            using (ui.Opened(new Declaration { Width = Sizing.Grow(), Height = Sizing.Grow(), Padding = Padding.Xy(BodyPadding, 0) })) DrawStack(ui, alone, area);
            if (_arrangementIsOld) ui.Again();
            return;
        }
        if (DragDivider(ui, _arrangement)) _arrangement = new(Layout, area, sizes);
        _arrangementIsOld = false;
        using (ui.Opened(new Declaration { Width = Sizing.Grow(), Height = Sizing.Grow(), Padding = Padding.Xy(BodyPadding, 0) })) DrawNode(ui, Layout.Root, _arrangement);
        if (_arrangementIsOld) ui.Again();
        else DrawTabTarget(ui, _arrangement);
    }

    private Sizing Pixels(int pixels) => Sizing.Fixed(pixels / Scale);

    private void DrawNode(PanelUi ui, DockNode node, DockArrangement arrangement)
    {
        // A panel that was just drawn may have opened or closed others: they have their places when all is laid out again.
        if (!arrangement.Places(node)) return;
        var box = arrangement.BoxOf(node);
        if (node is DockStack stack)
        {
            DrawStack(ui, stack, box);
            return;
        }
        var split = (DockSplit)node;
        using (ui.Opened(new Declaration { Direction = split.IsRow ? (byte)Direction.LeftToRight : (byte)Direction.TopToBottom, Width = Pixels(box.Width), Height = Pixels(box.Height) }))
            for (var index = 0; index < split.Children.Count; index++)
            {
                DrawNode(ui, split.Children[index], arrangement);
                if (arrangement.Dividers.FirstOrDefault(each => each.Split == split && each.Index == index) is not { Split: not null } divider) break;
                var number = DividerId(ui, divider);
                var isUsed = _divider is { } used && used.Split == split && used.Index == index;
                ui.Raw.Empty(new Declaration
                {
                    Id = ui.Name(number), Width = Pixels(divider.Box.Width), Height = Pixels(divider.Box.Height), Capture = true, Cursor = split.IsRow ? (byte)Cursor.ResizeEw : (byte)Cursor.ResizeNs, CornerRadius = Corners.All(1),
                    BackgroundColor = PanelUi.Of(isUsed ? ui.Shades.Accent : ui.IsOver(number) ? ui.Shades.Line : default),
                });
            }
    }

    private static ulong DividerId(PanelUi ui, PlacedDivider divider) => ui.IdOf($"divider.{divider.Box.X}.{divider.Box.Y}.{divider.Split.IsRow}");

    private bool DragDivider(PanelUi ui, DockArrangement arrangement)
    {
        if (!ui.PointerDown) _divider = null;
        if (ui.PointerPressed)
            foreach (var each in arrangement.Dividers)
                if (ui.IsOver(DividerId(ui, each))) _divider = (each.Split, each.Index, (each.Split.IsRow ? _pointer.X - each.Box.X : _pointer.Y - each.Box.Y));
        if (_divider is not { } used || arrangement.Dividers.FirstOrDefault(each => each.Split == used.Split && each.Index == used.Index) is not { Split: not null } divider) return false;
        ui.Raw.SetCursor(used.Split.IsRow ? (byte)Cursor.ResizeEw : (byte)Cursor.ResizeNs);
        var to = (int)MathF.Round((used.Split.IsRow ? _pointer.X : _pointer.Y) - used.Grip);
        if (to == (used.Split.IsRow ? divider.Box.X : divider.Box.Y)) return false;
        arrangement.Drag(divider, to);
        return true;
    }

    private void DrawStack(PanelUi ui, DockStack stack, PixelBox box)
    {
        var hidesTabs = stack.Tabs.Count == 0 || stack.HidesOneTab && stack.Tabs.Count == 1 && stack != StackAlone;
        var round = ui.Shades.Round;
        using var all = ui.Opened(new Declaration { Direction = Direction.TopToBottom, Width = Pixels(box.Width), Height = Pixels(box.Height) });
        if (!hidesTabs)
            using (Times.Of(TimedKind.Window, WindowTimes.Tabs)) DrawTabs(ui, stack, box.Width / Scale);
        var isFirst = !hidesTabs && stack.Tabs[0].IsActive;
        var corners = Corners.All(round);
        if (isFirst) corners.TopLeft = 0;
        using (ui.Opened(new Declaration
        {
            Width = Sizing.Grow(), Height = Sizing.Grow(), Direction = Direction.TopToBottom, BackgroundColor = PanelUi.Of(stack.Active is null ? ui.Shades.Around : ui.Shades.Panel), CornerRadius = corners,
            Clip = new Clip { Horizontal = true, Vertical = true, NoDragScroll = true }, Border = ui.EdgeOf(ui.Shades.PanelEdges, ui.Shades.Line),
        }))
            if (stack.Active is { } tab)
            {
                ui.Room = new Vector2(box.Width, box.Height) / Scale - new Vector2(0, hidesTabs ? 0 : ui.Shades.TabHeight);
                // A panel that asks where its parts are is told where they were: at a new place it is laid out once more before it is seen.
                var (open, place) = (PanelOf(tab), (box, hidesTabs, Scale));
                if (open.Place != place)
                {
                    open.Place = place;
                    ui.Again();
                }
                DrawPanel(ui, tab);
            }
            else if (stack.Home == DockHome.Middle) DrawNothingOpen(ui);
    }

    private RowObjects<NothingOpenAttribute, Action<PanelUi>> NothingOpen => field ??= new(Editor);

    /// <summary>The ways to begin, in the middle of what is empty.</summary>
    private void DrawNothingOpen(PanelUi ui)
    {
        // One that throws makes way for the next.
        if (Editor.Rows<NothingOpenAttribute>().OrderBy(row => row.Order).Select(row => (Row: row, Draw: NothingOpen.Of(row))).FirstOrDefault(each => each.Draw is { } made && !PluginCalls.IsLeftOut(made)) is not { Draw: { } draw, Row: var row }) return;
        using (ui.Opened(new Declaration { Width = Sizing.Grow(), Height = Sizing.Grow(), Direction = Direction.TopToBottom, AlignX = AlignX.CenterX, AlignY = AlignY.CenterY, Gap = 12 }))
        using (ui.Scope(row.Id)) ui.Guarded(draw, "drawing what stands where nothing is open", draw);
    }

    private void DrawPanel(PanelUi ui, DockTab tab)
    {
        var open = PanelOf(tab);
        ui.IsOf(BodyId(tab), tab.Panel, TitleOf(tab, Editor.FindRow(tab.Panel), open.Panel));
        using var scope = ui.Opened(new Declaration { Id = ui.Name(ui.IdOf(BodyId(tab))), Width = Sizing.Grow(), Height = Sizing.Grow(), Direction = Direction.TopToBottom });
        using (ui.Scope(tab.Key))
        {
            ui.EnterPanel(ui.ScopeNow);
            ui.DrawnTab = tab;
            if (open is { Panel: { } panel, Fault: null })
            {
                using var timed = Times.Of(TimedKind.Panel, tab.Panel);
                var (depth, inScope) = (ui.Depth, ui.ScopeNow);
                try
                {
                    panel.Draw(ui);
                    ui.CloseTo(depth, inScope);
                    return;
                }
                catch (Exception fault)
                {
                    Note(fault, "drawing a panel");
                    ui.CloseTo(depth, inScope);
                    open.Fault = fault.Message;
                    ui.Again();
                    return;
                }
            }
            DrawMissing(ui, tab, open);
        }
    }

    /// <summary>What is carried over a tab for a moment has its panel come to the front, for it to be dropped there.</summary>
    private void ComeForward(PanelUi ui, DockTab tab)
    {
        if (_carriedOver.Tab != tab || ui.Now - _carriedOver.Last > LongestStop) _carriedOver = (tab, ui.Now, ui.Now);
        _carriedOver.Last = ui.Now;
        if (ui.Now - _carriedOver.Since < ForwardAfter)
        {
            ui.Wake(ForwardStep);
            return;
        }
        Layout.Activate(tab);
        ui.Again();
    }

    private const float TabBarWidth = 26;

    /// <summary>What a tab shows: its icon, and its title.</summary>
    private (string Icon, string Title) FaceOf(DockTab tab)
    {
        var (row, panel) = (Editor.FindRow(tab.Panel), _panels.GetValueOrDefault(tab)?.Panel);
        string? icon = null;
        Guarded(panel, each => (icon = each.Icon) is null);
        return (icon ?? IconOf(tab, row), TitleOf(tab, row, panel));
    }

    private static float TabWidth(PanelUi ui, string title) => TabLeft + PanelUi.IconSize + TabGap + ui.WidthOf(title) + TabRight;

    /// <summary>Whether the titles of a stack have no room beside each other, and its icons tell its tabs apart: then only the one in front has its
    /// title. Those of files have one icon, and grow narrower.</summary>
    private bool ShowsOnlyIcons(PanelUi ui, DockStack stack, float room)
    {
        if (stack.Tabs.Count < 2) return false;
        var faces = stack.Tabs.Select(FaceOf).ToArray();
        return faces.Sum(face => TabWidth(ui, face.Title) + BetweenTabs) > room && faces.DistinctBy(face => face.Icon).Count() == faces.Length;
    }

    private void DrawTabs(PanelUi ui, DockStack stack, float room)
    {
        var onlyIcons = ShowsOnlyIcons(ui, stack, room);
        using var strip = ui.Opened(new Declaration { Width = Sizing.Grow(), Height = Sizing.Fixed(ui.Shades.TabHeight), Gap = BetweenTabs, AlignY = AlignY.Bottom, Clip = new Clip { Horizontal = true, NoDragScroll = true } });
        foreach (var tab in stack.Tabs.ToArray())
        {
            var id = TabId(tab);
            var number = ui.IdOf(id);
            var panel = _panels.GetValueOrDefault(tab)?.Panel;
            var (icon, title) = FaceOf(tab);
            var isShort = onlyIcons && !tab.IsActive;
            ui.IsOf(number, tab.Panel, title);
            var isOver = ui.IsWithin(number) && Drag.Payload is null;
            if (Drag.Payload is not (null or DockTab) && ui.IsWithin(number) && !tab.IsActive) ComeForward(ui, tab);
            if (ui.PointerPressed && ui.IsWithin(number) && !tab.IsActive)
            {
                Layout.Activate(tab);
                ui.Again();
            }
            if (tab.IsActive && ui.PointerPressed && ui.IsWithin(number)) _focused = PanelOf(tab).Panel ?? _focused;
            if (ui.RightClicked(id)) ui.ShowMenu(TabMenu(tab));
            ui.Drags(id, () => tab, title, icon);
            using (ui.Opened(new Declaration
            {
                Id = ui.Name(number), Height = Sizing.Fixed(ui.Shades.TabHeight), Width = Sizing.Fit(isShort ? 0 : tab.IsActive ? Math.Clamp(TabWidth(ui, title), LeastTabWidth, MostActiveTabWidth) : LeastTabWidth), Padding = new Padding { Left = TabLeft, Right = (ushort)(isShort ? TabLeft : TabRight) }, Gap = TabGap, AlignY = AlignY.CenterY, Capture = true, PreserveFocus = true,
                CornerRadius = new Corners { TopLeft = ui.Shades.Round, TopRight = ui.Shades.Round }, BackgroundColor = PanelUi.Of(tab.IsActive ? ui.Shades.Panel : isOver ? ui.Shades.Hover.WithAlpha(0.5f) : default),
                Border = tab.IsActive ? new Border { Color = PanelUi.Of(ui.Shades.Accent), Width = new Padding { Top = 2 } } : default,
            }))
            {
                ui.Icon(icon, tab.IsActive ? ui.Shades.Text : ui.Shades.Quiet);
                if (!isShort) ui.Text(title, tab.IsActive ? ui.Shades.Text : ui.Shades.Quiet);
                if (isOver && !isShort)
                {
                    if (ui.Mark(id + ".close", Icons.Cross, ui.Shades.Quiet, null, 12)) CloseTab(tab);
                }
                else if (panel is not null && Guarded(panel, each => each.Progress is not null)) ui.Progress(panel.Progress ?? 1, TabBarWidth);
                else if (panel is not null && Guarded(panel, each => each.IsChanged)) ui.Spot(ui.Shades.Text);
            }
            if (isShort) ui.TipOf(number, title);
        }
        if (stack == StackAlone) DrawWayBack(ui);
    }

    private string IconOf(DockTab tab, PluginRow? row) => row?.Icon ?? (_ownPanels.TryGetValue(tab.Panel, out var own) ? own.Icon : _offIcons.GetValueOrDefault(tab.Panel) ?? Icons.QuestionCircle);

    /// <summary>What each panel was called last: one whose plugin was switched off keeps its name on its tab.</summary>
    private readonly Dictionary<string, string> _lastTitles = [];
    /// <summary>The icons of those whose plugin is off.</summary>
    private readonly Dictionary<string, string> _offIcons = [];

    private string TitleOf(DockTab tab, PluginRow? row, Panel? panel)
    {
        string? own = null;
        if (panel is not null) Guarded(panel, each => (own = each.Title) is null);
        // What shows a file and was not looked at yet, as after a start, is called as the file is.
        if (own is null && Path.IsPathRooted(tab.State)) own = Path.GetFileName(tab.State).Split('.')[0];
        own ??= row?.Title(Words);
        var isMissing = row is null && !_ownPanels.ContainsKey(tab.Panel);
        if (own is not null) _lastTitles[tab.Panel] = own;
        if (own is null && row is null && !isMissing) own = Words[tab.Panel + ".title"];
        // Its plugin may have been off since the start: then its card tells.
        if (isMissing && !_offIcons.ContainsKey(tab.Panel) && OffWith(tab.Panel)?.Row is { } off)
        {
            _lastTitles.TryAdd(tab.Panel, off.Values.GetValueOrDefault("title") ?? RowValues.FromId(off.Id));
            _offIcons[tab.Panel] = off.Values.GetValueOrDefault("icon") ?? Icons.QuestionCircle;
        }
        return own ?? _lastTitles.GetValueOrDefault(tab.Panel) ?? tab.Panel;
    }

    private IReadOnlyList<MenuItem> TabMenu(DockTab tab) =>
    [
        .. EntriesOf(tab),
        new(Words["fluxion.shell.close"], () => CloseTab(tab)) { Icon = Icons.Cross, StartsGroup = true },
        new(Words["fluxion.shell.close-others"], () =>
        {
            foreach (var other in tab.Stack.Tabs.Where(each => each != tab).ToArray()) CloseTab(other);
        }) { Enabled = tab.Stack.Tabs.Count > 1 },
        new(Words[FullWindowCommand + ".title"], () => SwitchWhole(tab.Stack)) { Icon = Icons.Maximise, Keys = Keys.Map.Shown(FullWindowCommand), Ticked = StackAlone is not null, StartsGroup = true },
        .. Editor.FindRow(tab.Panel)?.Yes("several") == true
            ? (ReadOnlySpan<MenuItem>)[new(Words["fluxion.shell.another"], () => Open(tab.Panel, another: true)) { StartsGroup = true, Icon = Icons.Plus }] : [],
    ];

    private IReadOnlyList<MenuItem> EntriesOf(DockTab tab)
    {
        IReadOnlyList<MenuItem> own = [];
        if (_panels.TryGetValue(tab, out var open)) Guarded(open.Panel, panel => (own = panel.TabEntries).Count > 0);
        return own;
    }

    /// <summary>Where a dragged tab would go, and that it goes there.</summary>
    private void DrawTabTarget(PanelUi ui, DockArrangement arrangement)
    {
        if (Drag.Payload is not DockTab tab) return;
        var (x, y) = ((int)_pointer.X, (int)_pointer.Y);
        PixelBox preview;
        Action move;
        if (InsertAt(ui, arrangement, x, y) is { } insert)
        {
            preview = insert.Mark;
            move = () => Layout.Move(tab, insert.Stack, insert.Index);
        }
        else if (arrangement.TargetAt(x, y) is { } target)
        {
            preview = target.Preview;
            move = () =>
            {
                if (target.Side != DockSide.Into) Layout.Move(tab, target.Node, target.Side);
                else if (target.Node is DockStack stack && stack != tab.Stack) Layout.Move(tab, stack);
            };
        }
        else return;
        Drag.IsTaken = true;
        if (ui.PointerReleased)
        {
            Drag.Cancel();
            move();
            ui.Again();
            return;
        }
        ShowPreview(ui, preview);
    }

    /// <summary>Between which tabs a pixel of a row of tabs is.</summary>
    private (DockStack Stack, int Index, PixelBox Mark)? InsertAt(PanelUi ui, DockArrangement arrangement, int x, int y)
    {
        var height = (int)(ui.Shades.TabHeight * Scale);
        foreach (var (stack, box) in arrangement.Stacks)
        {
            if (!(box with { Height = height }).Holds(x, y) || stack.Tabs.Count == 0) continue;
            var (index, at) = (0, box.X);
            foreach (var each in stack.Tabs)
            {
                if (ui.BoxOf(TabId(each)) is not { } tab || x < (tab.X + tab.Width / 2) * Scale) break;
                (index, at) = (index + 1, (int)((tab.X + tab.Width) * Scale));
            }
            return (stack, index, new(at, box.Y, Math.Max(2, (int)(3 * Scale)), height));
        }
        return null;
    }

    private unsafe void ShowPreview(PanelUi ui, PixelBox box)
    {
        var place = new Floating { Attach = Attach.Root, Offset = new Vector2(box.X, box.Y) / Scale, ZIndex = Layer.Drop };
        ui.Raw.Empty(new Declaration
        {
            Floating = &place, Width = Pixels(box.Width), Height = Pixels(box.Height), Passthrough = true, CornerRadius = Corners.All(Math.Min(ui.Shades.Round, box.Width / Scale / 2)), BackgroundColor = PanelUi.Of(ui.Shades.Accent.WithAlpha(PreviewStrength)),
            Border = new Border { Color = PanelUi.Of(ui.Shades.Accent), Width = Padding.All(1) },
        });
    }
}
