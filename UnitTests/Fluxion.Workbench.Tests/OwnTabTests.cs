// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Docking;

namespace Fluxion.Workbench.Tests;

/// <summary>Tabs that show something of their own, as a scene in the middle and what moves in it below, when the panels are arranged anew.</summary>
static class OwnTabTests
{
    private const string Toy = "toy", Page = Toy + ".page", Line = Toy + ".line", Files = Toy + ".files", Output = Toy + ".output";
    private const string First = "one.scene", Second = "two.scene", Moves = "one.line";

    public static void Run() => Check.InFolder(folder =>
    {
        var plugins = Path.Combine(folder, "plugins");
        PluginWaysTests.Add(plugins, new() { Id = Toy, Rows = [Panel(Page, "Middle", several: true), Panel(Line, "Bottom", several: true), Panel(Files, "Bottom"), Panel(Output, "Bottom")] });
        Shell Opened() => new(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1400, Height = 900, UserFolder = Path.Combine(folder, "user"), Plugins = new() { Folders = [new(plugins, FromSource: true, Ours: false)] } });
        using (var shell = Opened())
        {
            shell.UseLayout(Arranged(Files, Output));
            shell.Open(Page, another: true, state: First);
            shell.Open(Page, another: true, state: Second);
            shell.Open(Line, another: true, state: Moves);
            shell.Frame();
            Check.Same(Shown(shell), $"Middle: {First} ({Second}) | Bottom: {Files} {Output} ({Moves})");

            // Each goes to where it is at home, and what was seen there is seen again.
            shell.Arrange(Arranged(Output));
            shell.Frame();
            Check.Same(Shown(shell), $"Middle: {First} ({Second}) | Bottom: {Output} ({Moves})", "arranged anew");
            shell.Open(Output);
            shell.Arrange(Arranged(Files, Output));
            Check.Same(Shown(shell), $"Middle: {First} ({Second}) | Bottom: ({Files}) {Output} {Moves}", "one behind another stays behind");
            shell.Arrange(new());
            Check.Same(Shown(shell), $"Middle: {First} ({Second}) | Bottom: ({Moves})", "where nothing else stands below");
            // One that the other arrangement has too stands there once.
            shell.Arrange(DockLayout.FromJson(shell.LayoutText()));
            Check.Same(Shown(shell), $"Middle: {First} ({Second}) | Bottom: ({Moves})", "the same again");
            shell.Frame();

            // An arrangement that is kept under a name is without what was open in it.
            var bare = DockLayout.FromJson(shell.ArrangementText());
            Check.True(!bare.Of(Line).Any() && !bare.Of(Page).Any(), shell.ArrangementText());
        }
        // And at the next start it is there.
        using (var again = Opened()) Check.Same(Shown(again), $"Middle: {First} ({Second}) | Bottom: ({Moves})", "after a new start");
    });

    private static RowCard Panel(string id, string home, bool several = false) =>
        new("panel", id, typeof(ToyRoom).FullName!, new Dictionary<string, string> { ["title"] = id, ["icon"] = "cube", ["home"] = home, ["several"] = several ? "true" : "false" }, null, null);

    private static DockLayout Arranged(params string[] below)
    {
        var layout = new DockLayout();
        foreach (var panel in below) layout.Open(panel, DockHome.Bottom);
        layout.Activate(layout.Find(below[0])!);
        return layout;
    }

    /// <summary>The tabs of each stack, by what they show, with the one in front in brackets.</summary>
    private static string Shown(Shell shell) => string.Join(" | ", shell.Layout.Stacks.Select(stack => $"{stack.Home}: " + string.Join(' ', stack.Items.Select(tab => tab.IsActive ? $"({tab.State ?? tab.Panel})" : tab.State ?? tab.Panel))));
}
