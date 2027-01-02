// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Docking;

namespace Fluxion.Workbench.Tests;

static class DockTests
{
    private const double Close = 1e-3;

    public static void Run()
    {
        OpensAtHome();
        OpensBelow();
        OpensApart();
        ComesBackWhereItWas();
        MovesTabs();
        KeepsWhatIsNotKnown();
        RefusesWhatIsNoLayout();
        StaysTidy();
    }

    /// <summary>The layout in short: rows in [ ], columns in ( ), stacks as their panels with the active one marked.</summary>
    public static string Short(DockNode node) => node switch
    {
        DockSplit { IsRow: true } row => $"[{string.Join(' ', row.Children.Select(Short))}]",
        DockSplit column => $"({string.Join(' ', column.Children.Select(Short))})",
        DockStack stack => stack.Tabs.Count == 0 ? "-" : string.Join(',', stack.Tabs.Select(tab => tab.Key + (tab.IsActive && stack.Tabs.Count > 1 ? "*" : ""))),
        _ => "?",
    };

    private static DockLayout Usual()
    {
        var layout = new DockLayout();
        layout.Open("scene");
        layout.Open("tree", DockHome.Left);
        layout.Open("inspector", DockHome.Right);
        layout.Open("files", DockHome.Bottom);
        layout.Open("output", DockHome.Bottom);
        return layout;
    }

    private static void OpensAtHome()
    {
        var layout = Usual();
        Check.Same(Short(layout.Root), "[tree (scene files,output*) inspector]");
        // One that is open comes to the front.
        layout.Open("files", DockHome.Left);
        Check.Same(Short(layout.Root), "[tree (scene files*,output) inspector]");
        Check.Same(layout.Open("scene", another: true).Key, "scene#2");
        Check.Same(Short(layout.Root), "[tree (scene,scene#2* files*,output) inspector]");
    }

    /// <summary>Some panels first stand under another one, in a stack of their own.</summary>
    private static void OpensBelow()
    {
        var layout = Usual();
        var opened = layout.Open("changed", DockHome.Right, below: "inspector");
        Check.Same(Short(layout.Root), "[tree (scene files,output*) (inspector changed)]");
        // Where it was put later it comes back.
        layout.Move(opened, layout.Find("files")!.Stack);
        layout.Close(layout.Find("changed")!);
        layout.Open("changed", DockHome.Right, below: "inspector");
        Check.Same(Short(layout.Root), "[tree (scene files,output,changed*) inspector]");
        // Without the other one it has its home.
        layout = Usual();
        layout.Open("changed", DockHome.Right, below: "nowhere");
        Check.Same(Short(layout.Root), "[tree (scene files,output*) inspector,changed*]");
    }

    /// <summary>One that is read beside the others has a stack of its own at the edge, and takes nobody's home.</summary>
    private static void OpensApart()
    {
        var layout = Usual();
        layout.Open("lesson", DockHome.Right, apart: true);
        Check.Same(Short(layout.Root), "[tree (scene files,output*) inspector lesson]");
        layout.Open("links", DockHome.Right);
        Check.Same(Short(layout.Root), "[tree (scene files,output*) inspector,links* lesson]");
        layout.Close(layout.Find("lesson")!);
        layout.Open("lesson", DockHome.Right, apart: true);
        Check.Same(Short(layout.Root), "[tree (scene files,output*) inspector,links* lesson]");
    }

    private static void ComesBackWhereItWas()
    {
        var layout = Usual();
        layout.Find("tree")!.State = "open: 3";
        var share = layout.Find("tree")!.Stack.Share;
        foreach (var panel in (string[])["tree", "output", "inspector"])
        {
            var before = Short(layout.Root);
            layout.Close(layout.Find(panel)!);
            Check.True(layout.Find(panel) is null);
            layout = DockLayout.FromJson(layout.ToJson());
            layout.Open(panel);
            Check.Same(Short(layout.Root), before);
        }
        Check.True(Math.Abs(layout.Find("tree")!.Stack.Share - share) < Close);
        Check.Same(layout.Find("tree")!.State, "open: 3");
        // The middle is there when nothing is in it.
        layout.Close(layout.Find("scene")!);
        Check.Same(Short(layout.Root), "[tree (- files,output*) inspector]");
    }

    private static void MovesTabs()
    {
        var layout = Usual();
        layout.Move(layout.Find("output")!, layout.Find("scene")!.Stack, DockSide.Right);
        Check.Same(Short(layout.Root), "[tree ([scene output] files) inspector]");
        layout.Move(layout.Find("files")!, layout.Find("tree")!.Stack);
        // The column had one part left, a row, whose parts then stand in the row outside.
        Check.Same(Short(layout.Root), "[tree,files* scene output inspector]");
        layout.Move(layout.Find("files")!, layout.Find("tree")!.Stack, 0);
        Check.Same(Short(layout.Root), "[files*,tree scene output inspector]");
        layout.Move(layout.Find("files")!, layout.Find("tree")!.Stack, 2);
        Check.Same(Short(layout.Root), "[tree,files* scene output inspector]");
        layout.Move(layout.Find("tree")!, layout.Root, DockSide.Below, 0.25);
        Check.Same(Short(layout.Root), "([files scene output inspector] tree)");
        Check.True(Math.Abs(layout.Find("tree")!.Stack.Share - 0.25) < Close);
        // A stack's only tab to its own side: nothing to do.
        layout.Move(layout.Find("tree")!, layout.Find("tree")!.Stack, DockSide.Left);
        Check.Same(Short(layout.Root), "([files scene output inspector] tree)");
        var row = (DockSplit)((DockSplit)layout.Root).Children[0];
        var (before, behind) = (row.Children[0].Share, row.Children[1].Share);
        layout.Resize(row, 0, 0.05);
        Check.True(Math.Abs(row.Children[0].Share - before - 0.05) < Close && Math.Abs(row.Children[1].Share - behind + 0.05) < Close);
        layout.Resize(row, 0, -5);
        Check.True(Math.Abs(row.Children[0].Share - DockLayout.LeastShare) < Close);
    }

    private static void KeepsWhatIsNotKnown()
    {
        const string Text = """
            { // written by hand
              "root": { "row": [
                { "share": 3, "tabs": ["scene", "gone.plugin.panel", "scene"], "active": 1, "stays": true, "home": "middle" },
                { "share": 1, "row": [ { "tabs": [ { "panel": "tree", "number": 2, "state": "a\nb" } ] }, { "tabs": [] }, ] },
              ] }
            }
            """;
        var layout = DockLayout.FromJson(Text);
        Check.Same(Short(layout.Root), "[scene,gone.plugin.panel* tree#2]");
        Check.True(Math.Abs(layout.Find("scene")!.Stack.Share - 0.75) < Close);
        Check.Same(layout.Find("tree#2")!.State, "a\nb");
        var again = layout.ToJson();
        Check.Same(DockLayout.FromJson(again).ToJson(), again);
    }

    private static void RefusesWhatIsNoLayout()
    {
        foreach (var text in (string[])["", "[]", "{}", """{ "root": 3 }""", """{ "root": { "row": 1 } }""", """{ "root": { "tabs": [3] } }""", """{ "root": { "tabs": [null] } }""", """{ "root": { "tabs": [{ "panel": null }] } }"""]) Check.Throws<FormatException>(() => DockLayout.FromJson(text));
        // Rows left with nothing in them are no rows.
        foreach (var text in (string[])["""{ "root": { "row": [] } }""", """{ "root": { "row": [{ "tabs": [] }] } }""", """{ "root": { "row": [{ "column": [{ "tabs": [] }, { "row": [] }] }] } }"""])
        {
            var layout = DockLayout.FromJson(text);
            layout.Open("a");
            Check.Same(Short(layout.Root), Short(OfOne("a").Root), text);
        }
        var mended = DockLayout.FromJson("""{ "root": { "row": [{ "column": [{ "tabs": [] }] }, { "column": [{ "tabs": ["a"] }, { "tabs": [] }] }, { "tabs": ["b"] }] } }""");
        Check.True(mended.Root is DockSplit { IsRow: true, Children: [DockStack, DockStack] });
        Tidy(mended.Root, null);
    }

    private static DockLayout OfOne(string panel)
    {
        var layout = new DockLayout();
        layout.Open(panel);
        return layout;
    }

    /// <summary>Many changes by chance: after each the tree is tidy, no tab is lost or doubled, and the file says the same.</summary>
    private static void StaysTidy()
    {
        const int Changes = 4000, Panels = 12;
        var chance = new Random(7);
        var layout = new DockLayout();
        var open = new HashSet<string>();
        for (var number = 0; number < Changes; number++)
        {
            var tabs = layout.Tabs.ToArray();
            var stacks = layout.Stacks.ToArray();
            switch (chance.Next(6))
            {
                case 0 or 1:
                    open.Add(layout.Open("p" + chance.Next(Panels), (DockHome)chance.Next(5), another: chance.Next(8) == 0 && tabs.Length < 2 * Panels).Key);
                    break;
                case 2 when tabs.Length > 0:
                    var closed = tabs[chance.Next(tabs.Length)];
                    open.Remove(closed.Key);
                    layout.Close(closed);
                    break;
                case 3 when tabs.Length > 0:
                    layout.Move(tabs[chance.Next(tabs.Length)], stacks[chance.Next(stacks.Length)], chance.Next(4));
                    break;
                case 4 when tabs.Length > 0:
                    DockNode beside = stacks[chance.Next(stacks.Length)];
                    if (chance.Next(3) == 0) beside = beside.Parent ?? beside;
                    layout.Move(tabs[chance.Next(tabs.Length)], beside, (DockSide)chance.Next(5), chance.NextDouble());
                    break;
                case 5 when layout.Root is DockSplit root:
                    layout.Resize(root, chance.Next(root.Children.Count - 1), chance.NextDouble() - 0.5);
                    break;
            }
            Tidy(layout.Root, null);
            Check.True(layout.Tabs.Select(tab => tab.Key).Order().SequenceEqual(open.Order()), $"change {number}: the tabs are those that were opened");
            Check.True(layout.Stacks.Count(stack => stack.Stays) == 1, "there is one middle");
            if (number % 50 == 0) Check.Same(DockLayout.FromJson(layout.ToJson()).ToJson().Length > 0 ? Short(DockLayout.FromJson(layout.ToJson()).Root) : "", Short(layout.Root));
        }
    }

    private static void Tidy(DockNode node, DockSplit? parent)
    {
        Check.True(node.Parent == parent);
        if (node is DockStack stack)
        {
            Check.True(stack.Stays || stack.Tabs.Count > 0);
            Check.True(stack.Tabs.Count == 0 ? stack.Active is null : stack.Tabs.Contains(stack.Active!));
            Check.True(stack.Tabs.All(tab => tab.Stack == stack));
            return;
        }
        var split = (DockSplit)node;
        Check.True(split.Children.Count > 1 && split.IsRow != parent?.IsRow);
        Check.True(Math.Abs(split.Children.Sum(part => part.Share) - 1) < Close && split.Children.All(part => part.Share > 0));
        foreach (var part in split.Children) Tidy(part, split);
    }
}
