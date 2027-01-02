// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
namespace Fluxion.Workbench.Docking;

/// <summary>Which panels are open and where: a tree of rows, columns and stacks of tabs. It knows panels by their ids
/// alone, so it can be kept, changed and read again whether their plugins are there or not.</summary>
/// <remarks>After each change the tree is tidy: no stack is empty but one that stays, no row has a single part, and no
/// row stands right in a row.</remarks>
public sealed partial class DockLayout
{
    /// <summary>The least of a row that a part keeps when its divider is dragged.</summary>
    public const double LeastShare = 0.04;
    private const double SideShare = 0.2, BottomShare = 0.3, HalfShare = 0.5;
    private const int MostClosed = 40;

    private readonly List<ClosedTab> _closed = [];

    /// <summary>A layout of one empty stack, the home of what stands in the middle.</summary>
    public DockLayout() => Root = NewMiddle();

    public DockNode Root { get; private set; }
    public IEnumerable<DockStack> Stacks => Root.Stacks;
    public IEnumerable<DockTab> Tabs => Root.Tabs;
    /// <summary>The whole id of the arrangement it was made from, to go back to it; null where it is of none.</summary>
    public string? From { get; set; }

    /// <summary>Raised after each change, for the window to draw and the layout to be saved.</summary>
    public event Action? Changed;

    /// <summary>A tab by its key; for a panel that is open once that is its id.</summary>
    public DockTab? Find(string key) => Tabs.FirstOrDefault(tab => tab.Key == key);

    /// <summary>All places of a panel.</summary>
    public IEnumerable<DockTab> Of(string panel) => Tabs.Where(tab => tab.Panel == panel);

    /// <summary>Shows a panel: the tab it has, brought to the front, or a new one where it last stood, or else at its home.</summary>
    /// <param name="another">Opens it once more though it is open.</param>
    /// <param name="below">The panel under which it first stands, in a stack of its own; its home counts where that one is not open.</param>
    /// <param name="apart">It first stands in a stack of its own at the side that is its home.</param>
    public DockTab Open(string panel, DockHome home = DockHome.Middle, bool another = false, string? below = null, bool apart = false)
    {
        if (!another && Of(panel).FirstOrDefault() is { } there)
        {
            Activate(there);
            return there;
        }
        var tab = NewTab(panel);
        if (_closed.FindLast(closed => closed.Panel == panel) is { } last)
        {
            _closed.Remove(last);
            tab.State = last.State;
            var beside = Tabs.Where(other => last.Beside.Contains(other.Key)).ToArray();
            if (beside.Length > 0) return last.Side == DockSide.Into ? AddTo(beside[0].Stack, tab, last.Index) : AddBeside(Around(beside), last.Side, tab, last.Share, last.Home, ofRow: true);
        }
        if (below is not null && Of(below).FirstOrDefault() is { } above) return AddBeside(above.Stack, DockSide.Below, tab, BottomShare, DockHome.None);
        if (apart && home is DockHome.Left or DockHome.Right) return AddBeside(Root, home == DockHome.Left ? DockSide.Left : DockSide.Right, tab, SideShare, DockHome.None);
        if (Stacks.FirstOrDefault(stack => stack.Home == home) is { } stack) return AddTo(stack, tab);
        var middle = Stacks.FirstOrDefault(stack => stack.Home == DockHome.Middle);
        return home switch
        {
            DockHome.Left => AddBeside(Root, DockSide.Left, tab, SideShare, home),
            DockHome.Right => AddBeside(Root, DockSide.Right, tab, SideShare, home),
            DockHome.Bottom => AddBeside(middle ?? Root, DockSide.Below, tab, BottomShare, home),
            _ => AddTo(middle ?? Stacks.First(), tab),
        };
    }

    /// <summary>Puts a new tab into a stack and in front.</summary>
    /// <param name="index">Its place among the tabs; the last where it is left out.</param>
    public DockTab Add(string panel, DockStack stack, int index = int.MaxValue) => AddTo(stack, NewTab(panel), index);

    /// <summary>Puts a new tab into a stack of its own beside a part of the window.</summary>
    /// <param name="share">How much it takes of what it stands beside.</param>
    public DockTab Add(string panel, DockNode beside, DockSide side, double share = HalfShare) =>
        side == DockSide.Into ? Add(panel, beside.Stacks.First()) : AddBeside(beside, side, NewTab(panel), share, DockHome.None);

    /// <summary>Moves a tab into a stack, or to another place in its own.</summary>
    /// <param name="index">Its place among the tabs as they stand before the move.</param>
    public void Move(DockTab tab, DockStack stack, int index = int.MaxValue)
    {
        var from = tab.Stack;
        if (from == stack && stack.Items.IndexOf(tab) < index) index--;
        TakeOut(tab);
        PutIn(stack, tab, index);
        Tidy(from);
        Changed.Tell();
    }

    /// <summary>Moves a tab into a stack of its own beside a part of the window. A stack's only tab moved to its own side
    /// stays where it is.</summary>
    public void Move(DockTab tab, DockNode beside, DockSide side, double share = HalfShare)
    {
        if (side == DockSide.Into)
        {
            Move(tab, beside.Stacks.First());
            return;
        }
        var from = tab.Stack;
        if (from == beside && from.Items.Count == 1 && !from.Stays) return;
        TakeOut(tab);
        PutIn(NewBeside(beside, side, share), tab, 0);
        Tidy(from);
        Changed.Tell();
    }

    /// <summary>Takes a tab away. <see cref="Open"/> puts its panel back to where it stood.</summary>
    public void Close(DockTab tab)
    {
        var stack = tab.Stack;
        _closed.RemoveAll(closed => closed.Key == tab.Key);
        _closed.Add(Remembered(tab));
        if (_closed.Count > MostClosed) _closed.RemoveAt(0);
        TakeOut(tab);
        Tidy(stack);
        Changed.Tell();
    }

    /// <summary>Lets go of where closed panels stood.</summary>
    public void ForgetClosed() => _closed.Clear();

    /// <summary>Brings a tab to the front of its stack.</summary>
    public void Activate(DockTab tab)
    {
        if (tab.IsActive) return;
        tab.Stack.Active = tab;
        Changed.Tell();
    }

    /// <summary>Moves the divider behind a part of a row: the part gains what the one behind it loses. Both keep a little.</summary>
    /// <param name="divider">The number of the part before the divider.</param>
    /// <param name="by">How much of the whole row, below 0 for the other way.</param>
    public void Resize(DockSplit split, int divider, double by)
    {
        var (before, behind) = (split.Parts[divider], split.Parts[divider + 1]);
        var both = before.Share + behind.Share;
        var least = Math.Min(LeastShare, both / 2);
        var share = Math.Clamp(before.Share + by, least, both - least);
        if (share == before.Share) return;
        (before.Share, behind.Share) = (share, both - share);
        Changed.Tell();
    }

    /// <summary>Gives the parts of a row the shares that they have in pixels.</summary>
    internal void Resize(DockSplit split, IReadOnlyList<int> sizes)
    {
        for (var index = 0; index < sizes.Count; index++) split.Parts[index].Share = Math.Max(1, sizes[index]);
        split.Even();
        Changed.Tell();
    }

    private static DockStack NewMiddle() => new() { Home = DockHome.Middle, Stays = true };

    private DockTab NewTab(string panel)
    {
        var number = 1;
        while (Tabs.Any(tab => tab.Panel == panel && tab.Number == number)) number++;
        return new(panel, number);
    }

    private DockTab AddTo(DockStack stack, DockTab tab, int index = int.MaxValue)
    {
        PutIn(stack, tab, index);
        Changed.Tell();
        return tab;
    }

    private DockTab AddBeside(DockNode beside, DockSide side, DockTab tab, double share, DockHome home, bool ofRow = false)
    {
        var stack = NewBeside(beside, side, share, ofRow);
        if (!Stacks.Any(other => other.Home == home)) stack.Home = home;
        return AddTo(stack, tab);
    }

    private static void PutIn(DockStack stack, DockTab tab, int index)
    {
        tab.Stack = stack;
        stack.Items.Insert(Math.Clamp(index, 0, stack.Items.Count), tab);
        stack.Active = tab;
    }

    private static void TakeOut(DockTab tab)
    {
        var stack = tab.Stack;
        var index = stack.Items.IndexOf(tab);
        stack.Items.RemoveAt(index);
        // The one that takes its place under the pointer, or the last.
        if (stack.Active == tab) stack.Active = stack.Items.Count == 0 ? null : stack.Items[Math.Min(index, stack.Items.Count - 1)];
    }

    /// <summary>A new empty stack beside a part, which gives it a share of its own room.</summary>
    /// <param name="ofRow">The share is one of the whole row, and all in it make room.</param>
    private DockStack NewBeside(DockNode beside, DockSide side, double share, bool ofRow = false)
    {
        share = Math.Clamp(share, LeastShare, 1 - LeastShare);
        var stack = new DockStack();
        var isRow = side is DockSide.Left or DockSide.Right;
        var isFirst = side is DockSide.Left or DockSide.Above;
        if (beside is DockSplit same && same.IsRow == isRow)
        {
            foreach (var part in same.Parts) part.Share *= 1 - share;
            stack.Share = share;
            same.Insert(isFirst ? 0 : same.Parts.Count, stack);
            return stack;
        }
        if (beside.Parent is { } row && row.IsRow == isRow)
        {
            if (ofRow)
            {
                foreach (var part in row.Parts) part.Share *= 1 - share;
                stack.Share = share;
            }
            else
            {
                stack.Share = beside.Share * share;
                beside.Share -= stack.Share;
            }
            row.Insert(row.Parts.IndexOf(beside) + (isFirst ? 0 : 1), stack);
            return stack;
        }
        var split = new DockSplit(isRow);
        Replace(beside, split);
        (beside.Share, stack.Share) = (1 - share, share);
        split.Insert(0, beside);
        split.Insert(isFirst ? 0 : 1, stack);
        return stack;
    }

    private void Replace(DockNode old, DockNode by)
    {
        by.Share = old.Share;
        by.Parent = old.Parent;
        if (old.Parent is { } parent) parent.Parts[parent.Parts.IndexOf(old)] = by;
        else Root = by;
    }

    /// <summary>Takes away a stack left empty, and the rows that then have nothing to divide.</summary>
    private void Tidy(DockStack stack)
    {
        if (stack.Items.Count > 0 || stack.Stays) return;
        if (stack.Parent is not { } split)
        {
            Root = NewMiddle();
            return;
        }
        split.Parts.Remove(stack);
        split.Even();
        Straighten(split);
    }

    /// <summary>Puts a row's only part in its place, and the parts of a row that stands in a row into that one.</summary>
    private void Straighten(DockSplit split)
    {
        DockNode left = split;
        if (split.Parts is [var only])
        {
            Replace(split, only);
            left = only;
        }
        if (left is not DockSplit inner || inner.Parent is not { } outer || outer.IsRow != inner.IsRow) return;
        var index = outer.Parts.IndexOf(inner);
        outer.Parts.RemoveAt(index);
        foreach (var part in inner.Parts)
        {
            part.Share *= inner.Share;
            outer.Insert(index++, part);
        }
    }

    /// <summary>The smallest part of the window that holds all of these tabs.</summary>
    private static DockNode Around(IReadOnlyList<DockTab> tabs)
    {
        DockNode node = tabs[0].Stack;
        while (node.Parent is { } parent && !tabs.All(tab => node.Stacks.Contains(tab.Stack))) node = parent;
        return node;
    }

    private static ClosedTab Remembered(DockTab tab)
    {
        var stack = tab.Stack;
        if (stack.Items.Count > 1 || stack.Stays || stack.Parent is not { } split)
            return new(tab.Panel, tab.Key, tab.State, [.. stack.Items.Where(other => other != tab).Select(other => other.Key)], DockSide.Into, stack.Items.IndexOf(tab), 1, stack.Home);
        var index = split.Parts.IndexOf(stack);
        var isFirst = index == 0;
        var neighbour = split.Parts[isFirst ? 1 : index - 1];
        var side = split.IsRow ? isFirst ? DockSide.Left : DockSide.Right : isFirst ? DockSide.Above : DockSide.Below;
        return new(tab.Panel, tab.Key, tab.State, [.. neighbour.Tabs.Select(other => other.Key)], side, 0, stack.Share, stack.Home);
    }

    /// <summary>Where a closed panel stood: by which others, on which side of them, and how much of its row it had.</summary>
    private sealed record ClosedTab(string Panel, string Key, string? State, IReadOnlyList<string> Beside, DockSide Side, int Index, double Share, DockHome Home);
}
