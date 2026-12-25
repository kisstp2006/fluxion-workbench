// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Platform;
using Fluxion.Plugins.Kernel;
using Fluxion.RendererCore.UI;

namespace Fluxion.Workbench.Interface;

/// <summary>An entry of a menu: something to do, or a menu of its own.</summary>
public sealed record MenuItem(string Title, Action? Run)
{
    public string? Icon { get; init; }
    /// <summary>The keys that do the same, shown at its end.</summary>
    public string? Keys { get; init; }
    public bool Enabled { get; init; } = true;
    public bool Ticked { get; init; }
    /// <summary>A line stands above it.</summary>
    public bool StartsGroup { get; init; }
    /// <summary>It takes something away.</summary>
    public bool IsDanger { get; init; }
    public IReadOnlyList<MenuItem> Entries { get; init; } = [];
    /// <summary>The whole id of the row it is of, for a person who asks what it is.</summary>
    public string? Of { get; init; }
}

public sealed unsafe partial class PanelUi
{
    private const ulong MenuId = 0x6D656E75;
    private const float LeastMenuWidth = 180;

    private IReadOnlyList<MenuItem>? _menu;
    private Vector2 _menuAt;
    private ulong _menuOwner;
    private string? _menuKin;
    /// <summary>It was opened by the press that is answered now, which is not one beside it.</summary>
    private bool _menuIsNew;
    /// <summary>Which entry is open at each depth.</summary>
    private readonly List<int> _menuPath = [];

    /// <summary>The entry the keys are at, in the innermost menu that is open; none yet where it is -1.</summary>
    private int _menuMark = -1;
    /// <summary>The menu is gone through with the keys. The pointer, which rests somewhere, counts again once it moves.</summary>
    private bool _menuByKeys;
    /// <summary>The marked entry is to be scrolled in sight.</summary>
    private bool _menuMarkMoved;

    public bool IsMenuOpen => _menu is not null;

    /// <summary>Opens a menu at the pointer.</summary>
    public void ShowMenu(IReadOnlyList<MenuItem> entries) => ShowMenu(entries, Pointer, 0);

    /// <summary>Opens a menu below a thing.</summary>
    public void ShowMenu(IReadOnlyList<MenuItem> entries, string below) => ShowMenu(entries, below, null);

    /// <param name="kin">What several menus have in common, as those of one bar.</param>
    internal void ShowMenu(IReadOnlyList<MenuItem> entries, string below, string? kin)
    {
        ShowMenu(entries, BoxOf(below) is { } box ? new(box.X, box.Y + box.Height + 2) : Pointer, IdOf(below));
        _menuKin = kin;
    }

    internal bool IsMenuFrom(string kin) => _menu is not null && _menuKin == kin;

    private void ShowMenu(IReadOnlyList<MenuItem> entries, Vector2 at, ulong owner)
    {
        ClosePopup();
        (_menu, _menuAt, _menuOwner, _menuIsNew) = (entries.Count > 0 ? entries : null, at, owner, true);
        _tipWords = null;
        _menuPath.Clear();
        (_menuMark, _menuByKeys) = (-1, false);
        Again();
    }

    /// <summary>The entries of the innermost menu that is open.</summary>
    private IReadOnlyList<MenuItem> MenuInFront => _menuPath.Aggregate(_menu!, static (entries, index) => entries[index].Entries);

    /// <summary>What a key does in the open menu. While one is open the keys are for it alone.</summary>
    /// <returns>1 or -1 where the next or the last menu of its bar is asked for, else 0.</returns>
    internal int MenuKey(Key key)
    {
        var entries = MenuInFront;
        var marked = _menuMark >= 0 && _menuMark < entries.Count ? entries[_menuMark] : null;
        switch (key)
        {
            case Key.Down: MarkNext(_menuMark, 1); break;
            case Key.Up: MarkNext(_menuMark < 0 ? 0 : _menuMark, -1); break;
            case Key.Home or Key.PageUp: MarkNext(-1, 1); break;
            case Key.End or Key.PageDown: MarkNext(0, -1); break;
            case Key.Right when marked is { Enabled: true, Entries.Count: > 0 }: OpenMarked(); break;
            case Key.Right: return _menuKin is null ? 0 : 1;
            case Key.Left when _menuPath.Count > 0:
                (_menuMark, _menuByKeys) = (_menuPath[^1], true);
                _menuPath.RemoveAt(_menuPath.Count - 1);
                break;
            case Key.Left: return _menuKin is null ? 0 : -1;
            case Key.Enter or Key.KpEnter or Key.Space when marked is not null: DoMarked(marked); break;
        }
        Again();
        return 0;
    }

    /// <summary>Goes to the next entry that begins with a letter, and does it where it is the only one.</summary>
    internal void MenuLetter(string letter)
    {
        var entries = MenuInFront;
        int[] fitting = [.. Enumerable.Range(1, entries.Count).Select(step => (Math.Max(_menuMark, -1) + step) % entries.Count)
            .Where(index => entries[index].Enabled && entries[index].Title.StartsWith(letter, StringComparison.CurrentCultureIgnoreCase))];
        if (fitting.Length == 0) return;
        Mark(fitting[0]);
        if (fitting.Length == 1) DoMarked(entries[fitting[0]]);
    }

    /// <summary>Marks the first entry, for a menu that was gone to with the keys.</summary>
    internal void MarkFirst() => MarkNext(-1, 1);

    private void MarkNext(int from, int by)
    {
        var entries = MenuInFront;
        for (var step = 1; step <= entries.Count; step++)
        {
            var index = ((from + by * step) % entries.Count + entries.Count) % entries.Count;
            if (!entries[index].Enabled) continue;
            Mark(index);
            return;
        }
    }

    private void Mark(int index)
    {
        (_menuMark, _menuByKeys, _menuMarkMoved) = (index, true, true);
        Again();
    }

    private void OpenMarked()
    {
        _menuPath.Add(_menuMark);
        MarkFirst();
    }

    /// <summary>What a plugin put into a menu fails alone.</summary>
    private static void Do(MenuItem item)
    {
        if (item.Run is { } run) PluginCalls.Do(run, $"doing \"{item.Title}\"", run);
    }

    private void DoMarked(MenuItem marked)
    {
        if (!marked.Enabled) return;
        if (marked.Entries.Count > 0) OpenMarked();
        else
        {
            CloseMenu();
            Do(marked);
        }
    }

    internal bool CloseMenu()
    {
        if (_menu is null) return false;
        (_menu, _menuOwner, _menuKin) = (null, 0, null);
        Again();
        return true;
    }

    /// <summary>Whether the open menu belongs to a thing, as a title in the bar.</summary>
    internal bool HasMenu(string id) => _menu is not null && _menuOwner == IdOf(id);

    internal void DrawMenu()
    {
        if (_menu is not { } entries) return;
        var isWithin = false;
        for (uint depth = 0; depth <= _menuPath.Count; depth++) isWithin |= IsWithin(Sub(MenuId, depth));
        if ((_input.Pressed || _input.RightPressed) && !_menuIsNew && !isWithin && (_menuKin is not null ? !IsWithin(_menuOwner) : true))
        {
            CloseMenu();
            return;
        }
        _menuIsNew = false;
        if (PointerMoved) _menuByKeys = false;
        var place = new Floating { Attach = Attach.Root, Offset = _menuAt, ZIndex = Layer.ContextMenu, KeepOnScreen = true };
        DrawMenu(entries, 0, place);
    }


    private void DrawMenu(IReadOnlyList<MenuItem> entries, int depth, Floating place)
    {
        var own = Sub(MenuId, (uint)depth);
        var (open, owner) = (-1, 0ul);
        using (Floats(own, place, LeastMenuWidth, 4, WindowSize.Y - 8))
        {
            var hasIcons = false;
            foreach (var entry in entries) hasIcons |= entry.Icon is not null || entry.Ticked;
            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                var number = Sub(own, 32 + (uint)index);
                if (entry.StartsGroup)
                    using (Inset(8, 4, 8, 4)) Rule();
                var isOpen = _menuPath.Count > depth && _menuPath[depth] == index;
                if (IsOver(number) && !isOpen && !_menuByKeys)
                {
                    var changes = _menuPath.Count > depth || entry.Entries.Count > 0;
                    if (_menuPath.Count > depth) _menuPath.RemoveRange(depth, _menuPath.Count - depth);
                    // Where the pointer rests the keys go on from.
                    _menuMark = entry.Entries.Count > 0 ? -1 : index;
                    if (entry.Entries.Count > 0) _menuPath.Add(index);
                    if (changes) Again();
                }
                if (entry.Enabled && entry.Entries.Count == 0 && Clicks(number))
                {
                    CloseMenu();
                    Do(entry);
                }
                var isMarked = _menuByKeys && depth == _menuPath.Count && _menuMark == index;
                if (isMarked && _menuMarkMoved) _menuMarkMoved = !ShowIn(own, number);
                if (entry.Of is { } row) IsOf(number, row, entry.Title);
                using (EntryBox(number, entry.Enabled, isOpen || isMarked, !_menuByKeys))
                {
                    var color = !entry.Enabled ? Shades.Off : entry.IsDanger ? Shades.Fault : Shades.Text;
                    if (hasIcons) Icon(entry.Ticked ? Icons.Check : entry.Icon, entry.Ticked ? Shades.Accent : entry.Enabled ? Shades.Quiet : Shades.Off);
                    Say(entry.Title, color, PlainFont, TextSize);
                    Spring();
                    if (entry.Keys is not null) Say("   " + entry.Keys, Shades.Off, PlainFont, SmallTextSize);
                    if (entry.Entries.Count > 0) Icon(Icons.ChevronRight, Shades.Quiet, 12);
                }
                if (isOpen) (open, owner) = (index, number);
            }
        }
        if (open < 0) return;
        var room = BoxOf(owner) is { } box && box.X + box.Width + LeastMenuWidth > WindowSize.X;
        DrawMenu(entries[open].Entries, depth + 1, new Floating
        {
            Attach = Attach.Id, To = Name(owner), ZIndex = Layer.ContextMenu, KeepOnScreen = true, Offset = new Vector2(room ? -4 : 4, -5),
            Anchor = new Anchor { ElementX = (byte)(room ? AlignX.Right : AlignX.Left), ParentX = (byte)(room ? AlignX.Left : AlignX.Right) },
        });
    }
}
