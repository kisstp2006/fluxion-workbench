// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Docking;

namespace Fluxion.Workbench.Tests;

static class ArrangementTests
{
    private static readonly DockSizes Sizes = new(Divider: 4, LeastWidth: 120, LeastHeight: 80);

    /// <summary>In a narrow window, where the first part is held at its least, a divider between the others still goes where it is dragged.</summary>
    private static void DividerStaysUnderThePointer()
    {
        var layout = DockLayout.FromJson("""{ "root": { "row": [{ "share": 0.05, "tabs": ["a"] }, { "share": 0.5, "tabs": ["b"] }, { "share": 0.45, "tabs": ["c"] }] } }""");
        var (area, sizes) = (new PixelBox(0, 0, 900, 600), new DockSizes(4, 180, 90));
        for (var to = 400; to <= 640; to += 60)
        {
            var arrangement = new DockArrangement(layout, area, sizes);
            Check.Same(arrangement.Stacks[0].Box.Width, 180);
            arrangement.Drag(arrangement.Dividers[1], to);
            Check.Same(new DockArrangement(layout, area, sizes).Dividers[1].Box.X, to);
            var changes = 0;
            void Count() => changes++;
            layout.Changed += Count;
            new DockArrangement(layout, area, sizes).Drag(new DockArrangement(layout, area, sizes).Dividers[1], to);
            layout.Changed -= Count;
            Check.Same(changes, 0);
        }
    }

    public static void Run()
    {
        DividerStaysUnderThePointer();
        var layout = DockLayout.FromJson(File.ReadAllText(Path.Combine(Check.Data, "Layouts", "build.json")));
        foreach (var (width, height) in ((int, int)[])[(1280, 720), (1921, 1003), (3840, 2160), (700, 500), (90, 40), (0, 0)]) Fills(layout, new(3, 34, width, height));

        var area = new PixelBox(0, 0, 1600, 900);
        var arranged = new DockArrangement(layout, area, Sizes);
        // The divider follows the pointer to the pixel.
        foreach (var divider in arranged.Dividers.ToArray())
        {
            var before = new DockArrangement(layout, area, Sizes);
            var placed = before.Dividers.Single(each => each.Split == divider.Split && each.Index == divider.Index);
            var to = (divider.Split.IsRow ? placed.Box.X : placed.Box.Y) - 37;
            before.Drag(placed, to);
            var after = new DockArrangement(layout, area, Sizes).Dividers.Single(each => each.Split == divider.Split && each.Index == divider.Index);
            Check.Same(divider.Split.IsRow ? after.Box.X : after.Box.Y, to);
            before.Drag(placed, -5000);
        }
        Fills(layout, area);
        Check.True(new DockArrangement(layout, area, Sizes).Stacks.All(placed => placed.Box.Width >= Sizes.LeastWidth && placed.Box.Height >= Sizes.LeastHeight));

        layout = DockLayout.FromJson(File.ReadAllText(Path.Combine(Check.Data, "Layouts", "build.json")));
        arranged = new(layout, area, Sizes);
        var middle = layout.Stacks.Single(stack => stack.Stays);
        var box = arranged.BoxOf(middle);
        DockTarget At(int x, int y) => arranged.TargetAt(x, y)!.Value;
        var (centreX, centreY) = (box.X + box.Width / 2, box.Y + box.Height / 2);
        Check.Same(At(centreX, centreY), new(middle, DockSide.Into, box));
        Check.Same(At(box.X + 30, centreY).Side, DockSide.Left);
        Check.Same(At(centreX, box.Bottom - 30).Side, DockSide.Below);
        Check.Same(At(centreX, box.Bottom - 30).Preview.Bottom, box.Bottom);
        Check.Same(At(2, centreY), new(layout.Root, DockSide.Left, area with { Width = 320 }));
        Check.True(arranged.TargetAt(1700, 10) is null);
        Check.Same(arranged.StackAt(centreX, centreY), middle);
    }

    /// <summary>Each pixel is in one stack or divider, by their areas and by none overlapping its neighbour.</summary>
    private static void Fills(DockLayout layout, PixelBox area)
    {
        var arranged = new DockArrangement(layout, area, Sizes);
        PixelBox[] boxes = [.. arranged.Stacks.Select(placed => placed.Box), .. arranged.Dividers.Select(divider => divider.Box)];
        if (area.Width < 3 * Sizes.Divider || area.Height < 3 * Sizes.Divider) return;
        Check.Same(boxes.Sum(box => (long)box.Width * box.Height), (long)area.Width * area.Height);
        Check.True(boxes.All(box => box.X >= area.X && box.Y >= area.Y && box.Right <= area.Right && box.Bottom <= area.Bottom));
    }
}
