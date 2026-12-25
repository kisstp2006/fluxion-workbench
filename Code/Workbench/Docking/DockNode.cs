// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Docking;

/// <summary>Where something goes beside a part of the window, or into it.</summary>
public enum DockSide { Into, Left, Right, Above, Below }

/// <summary>Where a panel first stands when nothing says where it stood. A stack may be the home of one of these.</summary>
public enum DockHome { None, Left, Middle, Right, Bottom }

/// <summary>A part of the window: a stack of tabs, or a row or column of parts.</summary>
public abstract class DockNode
{
    /// <summary>The row or column it is in; null for the whole window.</summary>
    public DockSplit? Parent { get; internal set; }

    /// <summary>How much of its row or column it takes, from 0 to 1; all in one row make 1.</summary>
    public double Share { get; internal set; } = 1;

    /// <summary>The stacks in it, from left to right and from top to bottom; itself where it is one.</summary>
    public abstract IEnumerable<DockStack> Stacks { get; }

    public IEnumerable<DockTab> Tabs => Stacks.SelectMany(stack => stack.Items);
}

/// <summary>Parts beside each other, or below each other.</summary>
public sealed class DockSplit : DockNode
{
    internal readonly List<DockNode> Parts = [];

    internal DockSplit(bool isRow) => IsRow = isRow;

    /// <summary>Beside each other; else below each other.</summary>
    public bool IsRow { get; }
    public IReadOnlyList<DockNode> Children => Parts;
    public override IEnumerable<DockStack> Stacks => Parts.SelectMany(part => part.Stacks);

    internal void Insert(int index, DockNode part)
    {
        part.Parent = this;
        Parts.Insert(index, part);
    }

    /// <summary>Makes the shares add up to 1 again.</summary>
    internal void Even()
    {
        var sum = Parts.Sum(part => part.Share);
        foreach (var part in Parts) part.Share = sum > 0 ? part.Share / sum : 1.0 / Parts.Count;
    }
}

/// <summary>Panels one behind the other, of which the active one is seen.</summary>
public sealed class DockStack : DockNode
{
    internal readonly List<DockTab> Items = [];

    internal DockStack() { }

    public new IReadOnlyList<DockTab> Tabs => Items;
    /// <summary>The tab in front; null in an empty stack.</summary>
    public DockTab? Active { get; internal set; }
    /// <summary>The kind of panels that first stand here.</summary>
    public DockHome Home { get; internal set; }
    /// <summary>It is there when it is empty too, as the place for documents is.</summary>
    public bool Stays { get; internal set; }
    /// <summary>Its tabs are not shown while there is only one.</summary>
    public bool HidesOneTab { get; internal set; }
    public override IEnumerable<DockStack> Stacks => [this];
}

/// <summary>A place for one panel. It is kept when no plugin gives that panel, so that nothing moves while a plugin is off.</summary>
public sealed class DockTab
{
    internal DockTab(string panel, int number) => (Panel, Number) = (panel, number);

    /// <summary>The id of the panel's row, <c>fluxion.tree.tree</c>.</summary>
    public string Panel { get; internal set; }
    /// <summary>1, or more for a panel that is open several times.</summary>
    public int Number { get; }
    /// <summary>The tab's name in this layout: the panel's id, and <c>#2</c> behind it for a second one.</summary>
    public string Key => Number == 1 ? Panel : $"{Panel}#{Number}";
    /// <summary>What the panel wants to find again: whatever text it gave last.</summary>
    public string? State { get; set; }
    public DockStack Stack { get; internal set; } = null!;
    public bool IsActive => Stack.Active == this;
}
