// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Platform;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;
using Command = Fluxion.Workbench.Commands.Command;

namespace Fluxion.Workbench;

public enum NoticeKind { Plain, Done, Warning, Fault }

/// <summary>A question in the middle of the window, over all else, which waits for an answer.</summary>
/// <param name="Answers">The buttons from left to right; the last one is what Enter presses, unless it takes something away.</param>
public sealed record Question(string Title, string? Text, params IReadOnlyList<string> Answers)
{
    /// <summary>Drawn between the text and the buttons: fields of a form.</summary>
    public Action<PanelUi>? Body { get; init; }
    /// <summary>The last answer takes something away: it is drawn so.</summary>
    public bool IsDanger { get; init; }
    public float Width { get; init; } = 440;
    /// <summary>Whether the last answer can be given now, as when a name is still empty.</summary>
    public Func<bool>? CanAnswer { get; init; }
    /// <summary>Asked after the body was drawn: true gives the last answer at once, as after a double click on one of many.</summary>
    public Func<bool>? AnswersNow { get; init; }
}

public sealed partial class Shell
{
    private (uint Dialog, TaskCompletionSource<IReadOnlyList<string>>? Answer) _askedFiles;

    /// <summary>Has the person choose files, or folders where the options say so, in the system's own dialog.</summary>
    /// <returns>Their whole paths; none where they thought better of it, where another dialog is open, or where the shell has
    /// no window.</returns>
    public Task<IReadOnlyList<string>> AskFiles(Platform.DialogOptions options)
    {
        if (_platform is not { } platform || _askedFiles.Answer is not null) return Task.FromResult<IReadOnlyList<string>>([]);
        options.Window = _window;
        var answer = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _askedFiles = (platform.OpenDialog(options), answer);
        return answer.Task;
    }

    /// <summary>What a question that was left with Escape is answered with.</summary>
    public const int NoAnswer = -1;
    private const string FindCommand = "fluxion.shell.search", CommandsCommand = "fluxion.shell.commands", SettingsCommand = "fluxion.shell.settings", CloseCommand = "fluxion.shell.close-tab", NextCommand = "fluxion.shell.next-tab", PreviousCommand = "fluxion.shell.previous-tab", ReopenCommand = "fluxion.shell.reopen-tab";
    /// <summary>The menu that has all panels and layouts; plugins may add to it.</summary>
    public const string WindowMenu = "fluxion.window";
    /// <summary>What stands before a row's id in the id of the command that opens that panel or takes that layout.</summary>
    public const string PanelCommand = "fluxion.shell.panel.", LayoutCommand = "fluxion.shell.layout.";
    private const string PanelGroup = "panels", LayoutGroup = "layouts";
    private const string QuickField = "quick.field", QuickRows = "quick.rows", CommandSign = ">";
    private const float QuickWidth = 620, QuickRow = 30, DialogTop = 0.28f, NoticeWidth = 360;
    private const int QuickShown = 12, MostFound = 200;
    private const double NoticeSeconds = 6;
    /// <summary>How much of the window is darkened behind a question.</summary>
    private const float Dimming = 0.55f;

    private readonly record struct Notice(string Words, NoticeKind Kind, string? Action, Action? Run, double Until);
    private sealed record OpenDialog(Question Question, TaskCompletionSource<int> Answer)
    {
        /// <summary>What its fields threw; they are not drawn any more, and it can only be left.</summary>
        public string? Fault { get; set; }
    }

    private readonly List<Notice> _notices = [];
    private readonly Queue<OpenDialog> _dialogs = [];
    private OpenDialog? _dialog;
    private QuickList? _quick;

    private sealed class QuickList(string typed)
    {
        public string Typed = typed;
        public int Picked;
        public bool Goes;
        public IReadOnlyList<QuickItem> Found = [];
        public string? FoundFor;
    }

    /// <summary>Gives what can be found by its name, besides the commands: files, the things of a scene. It is asked each time
    /// something is typed, and gives all; what fits is chosen here.</summary>
    public List<Func<IEnumerable<QuickItem>>> QuickSources { get; } = [];

    /// <summary>Asks something and waits for the answer, which is the number of a button; <see cref="NoAnswer"/> for Escape.
    /// Several at once come one after the other.</summary>
    public Task<int> Ask(Question question)
    {
        var dialog = new OpenDialog(question, new(TaskCreationOptions.RunContinuationsAsynchronously));
        if (_dialog is null) _dialog = dialog;
        else _dialogs.Enqueue(dialog);
        // The keys are for the question from now on, not for a field behind it.
        EndTyping();
        CloseQuickList();
        Redraw();
        return dialog.Answer.Task;
    }

    /// <summary>Says something at the window's foot for a few seconds; what went wrong stays until it is put away.</summary>
    /// <param name="action">A word to click on, and what it does.</param>
    public void Notify(string words, NoticeKind kind = NoticeKind.Plain, string? action = null, Action? run = null)
    {
        _notices.RemoveAll(each => each.Words == words);
        _notices.Add(new(words, kind, action, run, kind == NoticeKind.Fault ? double.PositiveInfinity : Now + NoticeSeconds));
        Redraw();
    }

    /// <summary>Opens the list that finds anything by its name.</summary>
    public void OpenQuickList(string typed = "")
    {
        _quick = new(typed);
        Redraw();
    }

    private void CloseQuickList()
    {
        if (_quick is null) return;
        _quick = null;
        _ui.Raw.ClearFocus();
        Redraw();
    }

    private void AddCommands()
    {
        Add(FindCommand, "Ctrl+P", () => OpenQuickList(), Icons.Search);
        Add(CommandsCommand, "Ctrl+Shift+P", () => OpenQuickList(CommandSign), Icons.Terminal);
        Add(SettingsCommand, "Ctrl+,", () => Open(Pages.SettingsPanel.Id), Icons.Settings);
        Add(CloseCommand, "Ctrl+W", () =>
        {
            if (PanelAtFront is { } panel) CloseTab(panel.Tab);
        });
        Add(NextCommand, "Ctrl+Tab", () => GoToTab(1));
        Add(PreviousCommand, "Ctrl+Shift+Tab", () => GoToTab(-1));
        Add(ReopenCommand, "Ctrl+Shift+T", () =>
        {
            if (_closed.TryPop(out var last)) Open(last.Panel, another: true, last.State);
        });
        AddPanel(Pages.SettingsPanel.Id, Icons.Settings, () => new Pages.SettingsPanel());
        Commands.Following = () => PanelCommands().Concat(LayoutCommands()).Concat(OwnLayouts.Commands());
        Commands.Refresh();

        void GoToTab(int by)
        {
            if (PanelAtFront?.Tab is not { } tab) return;
            var tabs = tab.Stack.Tabs;
            var next = tabs[(tabs.ToList().IndexOf(tab) + by + tabs.Count) % tabs.Count];
            Layout.Activate(next);
            _focused = PanelOf(next).Panel;
        }

        void Add(string id, string keys, Action run, string? icon = null) => Commands.Add(new(id, Words[id + ".title"], run) { Keys = [Chord.Parse(keys)], Icon = icon });
    }

    /// <summary>One for each panel there is, so that a closed one is found again. It is ticked while it is open.</summary>
    private IEnumerable<Command> PanelCommands() => Editor.Rows<PanelAttribute>().Where(row => !row.Yes("unlisted")).Select(row => new Command(PanelCommand + row.Id, row.Title(Words), () => Open(row.Id))
    {
        Icon = row.Icon, Order = row.Order, Menus = [WindowMenu], Group = PanelGroup, Tip = Words["fluxion.shell.a-panel"], Asked = () => CommandState.CanRun | (Layout.Of(row.Id).Any() ? CommandState.Ticked : 0),
    });

    private IEnumerable<Command> LayoutCommands() => Editor.Rows<LayoutAttribute>().Where(row => !row.Yes("unlisted")).Select(row => new Command(LayoutCommand + row.Id, row.Title(Words), () => UseLayout(row.Id))
    {
        Icon = row.Icon, Order = row.Order, Menus = [WindowMenu], Group = LayoutGroup, Tip = Words["fluxion.shell.a-layout"], Asked = () => CommandState.CanRun | (Layout.From == row.Id ? CommandState.Ticked : 0),
    });

    // ---- The list that finds

    private bool QuickKey(Key key, KeyAction action)
    {
        if (_quick is not { } quick) return false;
        switch (key)
        {
            case Key.Down: Move(1); return true;
            case Key.Up: Move(-1); return true;
            case Key.PageDown: Move(QuickShown - 1); return true;
            case Key.PageUp: Move(1 - QuickShown); return true;
            case Key.Enter or Key.KpEnter: quick.Goes = true; return true;
            case Key.Escape: CloseQuickList(); return true;
            default: return false;
        }
        void Move(int by)
        {
            var count = Math.Max(1, quick.Found.Count);
            quick.Picked = Math.Abs(by) == 1 ? (quick.Picked + by + count) % count : Math.Clamp(quick.Picked + by, 0, count - 1);
            _ui.Reveal(QuickRows, quick.Picked, QuickRow);
        }
    }

    /// <summary>What the open list has found, the best first.</summary>
    internal IEnumerable<string> QuickFound => _quick?.Found.Select(item => item.Title) ?? [];

    private void Find(QuickList quick)
    {
        if (quick.FoundFor == quick.Typed) return;
        quick.FoundFor = quick.Typed;
        quick.Picked = 0;
        var onlyCommands = quick.Typed.StartsWith(CommandSign, StringComparison.Ordinal);
        var typed = (onlyCommands ? quick.Typed[1..] : quick.Typed).Trim();
        IEnumerable<QuickItem> all = Commands.All.Where(command => !command.Unlisted && Commands.StateOf(command).HasFlag(CommandState.CanRun))
            .Select(command => new QuickItem(command.Title, () => Commands.Run(command.Id), command.Tip, command.Icon ?? Icons.Terminal, Keys.Map.Shown(command.Id)));
        if (!onlyCommands) all = QuickSources.SelectMany(static source => source()).Concat(all);
        quick.Found = [.. all.Select(item => (Item: item, Score: QuickMatch.Score(typed, item.Title))).Where(each => each.Score > 0).OrderByDescending(each => each.Score).ThenBy(each => each.Item.Title.Length).Take(MostFound).Select(each => each.Item)];
    }

    private unsafe void DrawQuickList(PanelUi ui)
    {
        if (_quick is not { } quick) return;
        var own = ui.IdOf("quick");
        if (ui.PointerPressed && ui.BoxOf(own) is not null && !ui.IsWithin(own))
        {
            CloseQuickList();
            return;
        }
        Find(quick);
        if (quick.Goes && quick.Found.Count > 0)
        {
            var item = quick.Found[quick.Picked];
            CloseQuickList();
            item.Run();
            return;
        }
        quick.Goes = false;
        var width = Math.Min(QuickWidth, ui.WindowSize.X - 40);
        var place = new Floating { Attach = Attach.Root, Offset = new Vector2(MathF.Round((ui.WindowSize.X - width) / 2), ui.Shades.TitleHeight + 6), ZIndex = Layer.Popup };
        using (Raised(ui, own, place, width, 6))
        {
            var typed = quick.Typed;
            if (ui.Search(QuickField, ref typed, Words["fluxion.shell.find"], height: 30)) quick.Typed = typed;
            if (quick.FoundFor is not null && !ui.IsTyping) ui.TypeInto(QuickField);
            ui.Space(4);
            if (quick.Found.Count == 0)
                using (ui.Row(QuickRow, padding: 10)) ui.Quiet(Words["fluxion.shell.nothing-found"]);
            var rows = Math.Min(QuickShown, quick.Found.Count);
            using (ui.Opened(new Declaration { Width = Sizing.Grow(), Height = Sizing.Fixed(rows * QuickRow) }))
                foreach (var index in ui.Rows(QuickRows, quick.Found.Count, QuickRow))
                {
                    var item = quick.Found[index];
                    using var row = ui.ListRow($"quick.{index}", index == quick.Picked, QuickRow, 10, 10);
                    ui.Icon(item.Icon);
                    ui.Text(item.Title);
                    ui.Fitting(item.Detail ?? "", ui.Shades.Off);
                    if (item.Keys is not null) ui.Badge(item.Keys);
                    if (!row.Clicked) continue;
                    quick.Picked = index;
                    quick.Goes = true;
                    ui.Again();
                }
        }
    }

    /// <summary>The ground of what stands over the window.</summary>
    private unsafe Part Raised(PanelUi ui, ulong number, Floating place, float width, int padding, int gap = 0) => ui.Opened(new Declaration
    {
        Id = ui.Name(number), Floating = &place, Direction = Direction.TopToBottom, Width = Sizing.Fixed(width), Height = Sizing.Fit(), Padding = Padding.All((ushort)padding), Gap = (ushort)gap, Capture = true, PreserveFocus = true,
        BackgroundColor = PanelUi.Of(ui.Shades.Menu), CornerRadius = Corners.All(ui.Shades.Round), Border = new Border { Color = PanelUi.Of(ui.Shades.Line), Width = Padding.All(1) },
        Shadow = new Shadow { Color = PanelUi.Of(ui.Shades.Shadow), Blur = 24, Offset = new Vector2(0, 8) },
    });

    // ---- Questions

    private unsafe void DrawDialog(PanelUi ui)
    {
        if (_dialog is not { } dialog) return;
        var question = dialog.Question;
        var all = new Floating { Attach = Attach.Root, ZIndex = Layer.Dialog };
        var canAnswer = false;
        int? answer = null;
        ui.Raw.Empty(new Declaration
        {
            Id = ui.Name(ui.IdOf("dialog.behind")), Floating = &all, Width = Sizing.Fixed(ui.WindowSize.X), Height = Sizing.Fixed(ui.WindowSize.Y), Capture = true, BackgroundColor = PanelUi.Of(ui.Shades.Around.WithAlpha(Dimming)),
        });
        var width = Math.Min(question.Width, ui.WindowSize.X - 40);
        var place = new Floating { Attach = Attach.Root, Offset = new Vector2(MathF.Round((ui.WindowSize.X - width) / 2), MathF.Round(ui.WindowSize.Y * DialogTop)), ZIndex = Layer.InDialog, KeepOnScreen = true };
        using (Raised(ui, ui.IdOf("dialog"), place, width, 18, 12))
        using (ui.Scope("dialog"))
        {
            ui.Heading(question.Title);
            if (question.Text is not null) ui.Paragraph(question.Text);
            DrawBody(ui, dialog);
            canAnswer = dialog.Fault is null && (question.CanAnswer is not { } can || Asked(can));
            using (ui.Row(gap: 8, right: true))
                for (var index = 0; index < question.Answers.Count; index++)
                {
                    var isLast = index == question.Answers.Count - 1;
                    var kind = !isLast ? ButtonKind.Plain : question.IsDanger ? ButtonKind.Danger : ButtonKind.Main;
                    if (ui.Button($"answer.{index}", question.Answers[index], kind: kind, enabled: !isLast || canAnswer)) answer = index;
                }
        }
        if (ui.EscapePressed) answer ??= NoAnswer;
        if (ui.EnterPressed && !question.IsDanger && canAnswer) answer ??= question.Answers.Count - 1;
        if (canAnswer && question.AnswersNow is { } now && Asked(now)) answer ??= question.Answers.Count - 1;
        if (answer is not { } given) return;
        _dialog = _dialogs.TryDequeue(out var next) ? next : null;
        ui.Again();
        dialog.Answer.TrySetResult(given);
    }

    private static void DrawBody(PanelUi ui, OpenDialog dialog)
    {
        var (depth, scope) = (ui.Depth, ui.ScopeNow);
        try
        {
            if (dialog.Fault is null) dialog.Question.Body?.Invoke(ui);
        }
        catch (Exception fault)
        {
            ui.CloseTo(depth, scope);
            dialog.Fault = fault.Message;
        }
        if (dialog.Fault is not null) ui.Paragraph(dialog.Fault, ui.Shades.Fault);
    }

    // ---- Notices

    private unsafe void DrawNotices(PanelUi ui)
    {
        _notices.RemoveAll(each => each.Until <= ui.Now);
        if (_notices.Count == 0) return;
        ui.Wake(Math.Min(NoticeSeconds, _notices.Min(each => each.Until) - ui.Now));
        var place = new Floating
        {
            Attach = Attach.Root, ZIndex = Layer.Toast, Offset = new Vector2(-12, -ui.Shades.StatusHeight - 8), Anchor = new Anchor { ElementX = AlignX.Right, ParentX = AlignX.Right, ElementY = AlignY.Bottom, ParentY = AlignY.Bottom },
        };
        using (ui.Opened(new Declaration { Floating = &place, Direction = Direction.TopToBottom, Gap = 8, Width = Sizing.Fixed(NoticeWidth) }))
            for (var index = 0; index < _notices.Count; index++)
            {
                var notice = _notices[index];
                var (icon, color) = notice.Kind switch
                {
                    NoticeKind.Done => (Icons.CheckCircle, ui.Shades.Done),
                    NoticeKind.Warning => (Icons.WarningTriangle, ui.Shades.Warning),
                    NoticeKind.Fault => (Icons.CrossCircle, ui.Shades.Fault),
                    _ => (Icons.InfoCircle, ui.Shades.Quiet),
                };
                using (ui.Scope("notice." + notice.Words))
                using (ui.Opened(new Declaration
                {
                    Width = Sizing.Grow(), Padding = Padding.Xy(12, 10), Gap = 10, CornerRadius = Corners.All(ui.Shades.Round), BackgroundColor = PanelUi.Of(ui.Shades.Menu), Capture = true,
                    Border = new Border { Color = PanelUi.Of(ui.Shades.Line), Width = Padding.All(1) }, Shadow = new Shadow { Color = PanelUi.Of(ui.Shades.Shadow), Blur = 16, Offset = new Vector2(0, 4) },
                }))
                {
                    ui.Icon(icon, color);
                    using (ui.Column(gap: 6))
                    {
                        ui.Paragraph(notice.Words, ui.Shades.Text);
                        if (notice.Action is not null && ui.WordLink("act", notice.Action))
                        {
                            _notices.RemoveAt(index--);
                            Safely(() => notice.Run?.Invoke());
                            continue;
                        }
                    }
                    if (ui.Mark("away", Icons.Cross, ui.Shades.Off, null, 14)) _notices.Remove(notice);
                }
            }
    }
}
