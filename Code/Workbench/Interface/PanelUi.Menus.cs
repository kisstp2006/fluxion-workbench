// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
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
        Again();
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
                if (IsOver(number) && !isOpen)
                {
                    if (_menuPath.Count > depth) _menuPath.RemoveRange(depth, _menuPath.Count - depth);
                    if (entry.Entries.Count > 0) _menuPath.Add(index);
                    Again();
                }
                if (entry.Enabled && entry.Entries.Count == 0 && Clicks(number))
                {
                    CloseMenu();
                    entry.Run?.Invoke();
                }
                using (EntryBox(number, entry.Enabled))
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
