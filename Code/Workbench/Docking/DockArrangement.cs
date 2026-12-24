// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Docking;

/// <summary>A box on whole pixels.</summary>
public readonly record struct PixelBox(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool Holds(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}

public readonly record struct PlacedStack(DockStack Stack, PixelBox Box);

/// <summary>The gap between two parts of a row or column, to be dragged.</summary>
/// <param name="Index">The number of the part before it.</param>
public readonly record struct PlacedDivider(DockSplit Split, int Index, PixelBox Box);

/// <summary>Where a dragged tab would go.</summary>
/// <param name="Preview">The room it would take, to be shown while it is dragged.</param>
public readonly record struct DockTarget(DockNode Node, DockSide Side, PixelBox Preview);

/// <summary>The sizes a layout is arranged by, in pixels.</summary>
public readonly record struct DockSizes(int Divider, int LeastWidth, int LeastHeight);

/// <summary>A layout in a window of a size: the box of each stack and divider, all on whole pixels and without a gap.</summary>
public sealed class DockArrangement
{
    /// <summary>How far from a stack's side, as a part of its size, a tab is dropped beside it rather than into it, and how
    /// many pixels from the window's side beside everything.</summary>
    private const double SideZone = 0.25;
    private const int EdgeZone = 14;
    private const double WholeWindowShare = 0.2, HalfShare = 0.5;

    private readonly Dictionary<DockNode, PixelBox> _boxes = [];
    private readonly List<PlacedStack> _stacks = [];
    private readonly List<PlacedDivider> _dividers = [];
    private readonly DockSizes _sizes;

    public DockArrangement(DockLayout layout, PixelBox area, DockSizes sizes)
    {
        (Layout, Area, _sizes) = (layout, area, sizes);
        Place(layout.Root, area);
    }

    public DockLayout Layout { get; }
    public PixelBox Area { get; }
    public IReadOnlyList<PlacedStack> Stacks => _stacks;
    public IReadOnlyList<PlacedDivider> Dividers => _dividers;
    public PixelBox BoxOf(DockNode node) => _boxes[node];
    /// <summary>Whether a part was in the layout when it was arranged.</summary>
    public bool Places(DockNode node) => _boxes.ContainsKey(node);

    public DockStack? StackAt(int x, int y) => _stacks.Find(placed => placed.Box.Holds(x, y)).Stack;

    public PlacedDivider? DividerAt(int x, int y) => _dividers.FindIndex(divider => divider.Box.Holds(x, y)) is >= 0 and var index ? _dividers[index] : null;

    /// <summary>Moves a divider so that it begins at a pixel, x in a row and y in a column. The arrangement is old then.</summary>
    public void Drag(PlacedDivider divider, int to)
    {
        var (split, index) = (divider.Split, divider.Index);
        var (before, behind) = (_boxes[split.Children[index]], _boxes[split.Children[index + 1]]);
        var room = Room(split, _boxes[split]);
        if (room <= 0) return;
        var (start, end) = split.IsRow ? (before.X, behind.Right) : (before.Y, behind.Bottom);
        var least = start + Least(split.Children[index], split.IsRow);
        var most = end - _sizes.Divider - Least(split.Children[index + 1], split.IsRow);
        if (most < least) return;
        // All of the row is taken as it is seen now: one that is held at its least would else give the others another size than the wanted.
        var sizes = split.Children.Select(part => split.IsRow ? _boxes[part].Width : _boxes[part].Height).ToArray();
        var both = sizes[index] + sizes[index + 1];
        var wanted = Math.Clamp(to, least, most) - start;
        if (sizes[index] == wanted) return;
        sizes[index] = wanted;
        sizes[index + 1] = both - sizes[index];
        Layout.Resize(split, sizes);
    }

    /// <summary>Where a tab dropped at a pixel goes: beside everything at the window's sides, beside a stack at its sides,
    /// else into it. Null outside of all.</summary>
    public DockTarget? TargetAt(int x, int y)
    {
        if (!Area.Holds(x, y)) return null;
        if (Layout.Root is DockSplit && Side(Area, x, y, EdgeZone, EdgeZone) is { } edge) return new(Layout.Root, edge, Part(Area, edge, WholeWindowShare));
        var index = _stacks.FindIndex(placed => placed.Box.Holds(x, y));
        if (index < 0) return null;
        var (stack, box) = _stacks[index];
        var side = Side(box, x, y, (int)(box.Width * SideZone), (int)(box.Height * SideZone)) ?? DockSide.Into;
        return new(stack, side, Part(box, side, HalfShare));
    }

    /// <summary>The side a point is nearest to among those it is within a zone of.</summary>
    private static DockSide? Side(PixelBox box, int x, int y, int zoneX, int zoneY)
    {
        (DockSide Side, double Depth)[] sides =
        [
            (DockSide.Left, (x - box.X) / (double)Math.Max(1, zoneX)), (DockSide.Right, (box.Right - 1 - x) / (double)Math.Max(1, zoneX)),
            (DockSide.Above, (y - box.Y) / (double)Math.Max(1, zoneY)), (DockSide.Below, (box.Bottom - 1 - y) / (double)Math.Max(1, zoneY)),
        ];
        var nearest = sides.MinBy(side => side.Depth);
        return nearest.Depth < 1 ? nearest.Side : null;
    }

    private static PixelBox Part(PixelBox box, DockSide side, double share)
    {
        var (width, height) = ((int)(box.Width * share), (int)(box.Height * share));
        return side switch
        {
            DockSide.Left => box with { Width = width },
            DockSide.Right => box with { X = box.Right - width, Width = width },
            DockSide.Above => box with { Height = height },
            DockSide.Below => box with { Y = box.Bottom - height, Height = height },
            _ => box,
        };
    }

    private void Place(DockNode node, PixelBox box)
    {
        _boxes[node] = box;
        if (node is DockStack stack)
        {
            _stacks.Add(new(stack, box));
            return;
        }
        var split = (DockSplit)node;
        var at = split.IsRow ? box.X : box.Y;
        var sizes = SizesOf(split, Room(split, box));
        for (var index = 0; index < sizes.Length; index++)
        {
            PixelBox Along(int size) => split.IsRow ? box with { X = at, Width = size } : box with { Y = at, Height = size };
            Place(split.Children[index], Along(sizes[index]));
            at += sizes[index];
            if (index == sizes.Length - 1) break;
            _dividers.Add(new(split, index, Along(_sizes.Divider)));
            at += _sizes.Divider;
        }
    }

    /// <summary>What the parts of a row have between them, without its dividers.</summary>
    private int Room(DockSplit split, PixelBox box) => Math.Max(0, (split.IsRow ? box.Width : box.Height) - _sizes.Divider * (split.Children.Count - 1));

    /// <summary>The parts' sizes by their shares. One that would be too small gets its least from the others, while there is
    /// enough for all.</summary>
    private int[] SizesOf(DockSplit split, int room)
    {
        var least = split.Children.Select(part => Least(part, split.IsRow)).ToArray();
        var enough = least.Sum() <= room;
        var wanted = split.Children.Select(part => part.Share * room).ToArray();
        var held = new bool[wanted.Length];
        while (enough && Enumerable.Range(0, wanted.Length).Any(index => !held[index] && wanted[index] < least[index]))
        {
            for (var index = 0; index < wanted.Length; index++) held[index] |= wanted[index] < least[index];
            var left = room - Enumerable.Range(0, wanted.Length).Where(index => held[index]).Sum(index => least[index]);
            var shares = Enumerable.Range(0, wanted.Length).Where(index => !held[index]).Sum(index => split.Children[index].Share);
            for (var index = 0; index < wanted.Length; index++) wanted[index] = held[index] ? least[index] : left * split.Children[index].Share / shares;
        }
        // Each end is rounded, not each size, so that they fill the room to the pixel.
        var sizes = new int[wanted.Length];
        double sum = 0;
        var end = 0;
        for (var index = 0; index < sizes.Length; index++)
        {
            sum += wanted[index];
            var next = index == sizes.Length - 1 ? room : (int)Math.Round(sum);
            (sizes[index], end) = (next - end, next);
        }
        return sizes;
    }

    private int Least(DockNode node, bool width)
    {
        if (node is not DockSplit split) return width ? _sizes.LeastWidth : _sizes.LeastHeight;
        var parts = split.Children.Select(part => Least(part, width));
        return split.IsRow == width ? parts.Sum() + _sizes.Divider * (split.Children.Count - 1) : parts.Max();
    }
}
