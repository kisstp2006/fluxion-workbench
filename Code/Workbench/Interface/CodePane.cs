// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Platform;

namespace Fluxion.Workbench.Interface;

/// <summary>A place to work in a text with colours, numbers, what is said of its lines, and a bar to find something in it. A panel has one for each text.
/// <code>
/// _pane = new(shell, new ShaderInks());
/// _pane.Work.Changed += change => document.Write(change);
/// _pane.Draw(ui);
/// </code></summary>
public sealed class CodePane
{
    private const string Field = "text", FindField = "find";
    private const float FindWidth = 240, FindHeight = 24;

    private readonly Shell _shell;
    private readonly PaintedLines _painted;
    private List<int> _found = [];
    private string _sought = "", _soughtIn = "";
    private bool _isFinding, _typesFind;

    public CodePane(Shell shell, CodeInks? inks = null)
    {
        _shell = shell;
        _painted = new(Work, inks);
        Work.Asks = Press;
    }

    public CodeWork Work { get; } = new();
    /// <summary>What is said of its lines, in their order.</summary>
    public IReadOnlyList<CodeMark> Marks { get; set; } = [];

    public void Draw(PanelUi ui)
    {
        using var all = ui.Column(fills: true);
        if (_isFinding) DrawFind(ui);
        if (ui.CodeField(Field, Work, new(_painted, Marks, _isFinding ? Found() : [], _sought.Length))) ui.ShowMenu(Menu());
    }

    /// <summary>Has the keys from now on.</summary>
    public void TakeKeys() => Work.WantsKeys = true;

    // ---- Finding

    /// <summary>Opens the bar with what is marked, if that is within a line.</summary>
    public void Find()
    {
        if (Work.HasMarked && !Work.MarkedText.Contains('\n')) _sought = Work.MarkedText;
        (_isFinding, _typesFind) = (true, true);
        _shell.Redraw();
    }

    private List<int> Found()
    {
        if (_soughtIn == Work.Text && ReferenceEquals(_foundFor, _sought)) return _found;
        (_soughtIn, _foundFor, _found) = (Work.Text, _sought, []);
        if (_sought.Length == 0) return _found;
        for (var at = 0; (at = Work.Text.IndexOf(_sought, at, StringComparison.CurrentCultureIgnoreCase)) >= 0; at += _sought.Length) _found.Add(at);
        return _found;
    }
    private string? _foundFor;

    /// <summary>Marks the next place, or the one before, and goes round at the end.</summary>
    private void GoToFound(bool back)
    {
        if (Found() is not { Count: > 0 } found) return;
        var (start, end) = Work.Marked;
        var next = back ? found.FindLastIndex(place => place < start) : found.FindIndex(place => place >= end);
        var at = found[next >= 0 ? next : back ? ^1 : 0];
        Work.Mark(at, at + _sought.Length);
        _shell.Redraw();
    }

    private void DrawFind(PanelUi ui)
    {
        using (ui.Bar())
        {
            if (_typesFind)
            {
                _typesFind = false;
                ui.TypeInto(FindField);
            }
            if (ui.Search(FindField, ref _sought, Word("find"), out var isEntered, FindWidth, FindHeight) && Found() is { Count: > 0 } found && !found.Contains(Work.Marked.Start))
                GoToFound(back: false);
            if (isEntered) GoToFound(ui.Shift);
            var all = Found();
            ui.Quiet(_sought.Length == 0 ? "" : all.Count == 0 ? Word("found.none") : _shell.Words.Say("fluxion.shell.code.found", ("which", all.IndexOf(Work.Marked.Start) + 1), ("count", all.Count)));
            ui.Spring();
            if (ui.Tool("before", Icons.ArrowUp, enabled: all.Count > 0, tip: Word("found.before") + "  Shift+F3")) GoToFound(back: true);
            if (ui.Tool("next", Icons.ArrowDown, enabled: all.Count > 0, tip: Word("found.next") + "  F3")) GoToFound(back: false);
            if (ui.Tool("close", Icons.Cross, tip: Word("find.close"))) CloseFind();
        }
        ui.Rule();
    }

    private void CloseFind()
    {
        _isFinding = false;
        TakeKeys();
        _shell.Redraw();
    }

    // ---- Keys and the menu

    private bool Press(Key key, Mods held)
    {
        switch (key)
        {
            case Key.F when held == Mods.Control: Find(); return true;
            case Key.F3 when (held & ~Mods.Shift) == 0: GoToFound(held.HasFlag(Mods.Shift)); return true;
            case Key.Escape when _isFinding && !Work.HasMarked: CloseFind(); return true;
            default: return false;
        }
    }

    private IReadOnlyList<MenuItem> Menu() =>
    [
        new(Word("cut"), () => Work.Cut(Copies)) { Keys = "Ctrl+X", Enabled = !Work.IsReadOnly },
        new(Word("copy"), () => Work.Copy(Copies)) { Icon = Icons.ClipboardCopy, Keys = "Ctrl+C" },
        new(Word("paste"), () => Work.Write(_shell.Clipboard)) { Icon = Icons.Clipboard, Keys = "Ctrl+V", Enabled = !Work.IsReadOnly && _shell.Clipboard.Length > 0 },
        new(Word("remark"), Work.TurnRemarks) { Keys = "Ctrl+/", Enabled = !Work.IsReadOnly, StartsGroup = true },
        new(Word("find.open"), Find) { Icon = Icons.Search, Keys = "Ctrl+F", StartsGroup = true },
    ];

    private void Copies(string words) => _shell.Clipboard = words;
    private string Word(string id) => _shell.Words["fluxion.shell.code." + id];
}
