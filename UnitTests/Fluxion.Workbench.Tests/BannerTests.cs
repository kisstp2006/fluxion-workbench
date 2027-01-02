// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Docking;

namespace Fluxion.Workbench.Tests;

/// <summary>The bar below the title that stays until what it says is over.</summary>
static class BannerTests
{
    private const string Toy = "toy", Page = Toy + ".page";

    public static void Run() => Check.InFolder(folder =>
    {
        var plugins = Path.Combine(folder, "plugins");
        PluginWaysTests.Add(plugins, new()
        {
            Id = Toy, Rows = [new("panel", Page, typeof(ToyRoom).FullName!, new Dictionary<string, string> { ["title"] = "Page", ["icon"] = "cube", ["home"] = "Middle" }, null, null)],
        });
        using var shell = new Shell(new ShellOptions
        {
            Title = "Test", Offscreen = true, Software = true, Width = 1400, Height = 900, UserFolder = Path.Combine(folder, "user"), Plugins = new() { Folders = [new(plugins, FromSource: true, Ours: false)] },
        });
        shell.Open(Page);
        void Frames()
        {
            for (var frame = 0; frame < 3; frame++) shell.Frame();
        }
        float Top() => shell.Ui.BoxOf("panel." + shell.Layout.Stacks.First().Active!.Key)!.Value.Y;
        Frames();
        var before = Top();

        var ended = 0;
        shell.Banner = new("Some plugins are off.", "Start normally", () =>
        {
            ended++;
            shell.Banner = null;
        });
        Frames();
        Check.Same(Top() - before, Banner.Height, "the panels begin below it");
        Fluxion.RendererCore.UI.Box button;
        using (shell.Ui.Scope("banner")) button = shell.Ui.BoxOf("end")!.Value;
        shell.PointerMoved(button.X + button.Width / 2, button.Y + button.Height / 2);
        shell.Frame();
        shell.PointerButton(MouseButton.Left, true);
        shell.PointerButton(MouseButton.Left, false);
        Frames();
        Check.Same(ended, 1, "its button ends it");
        Check.Same(Top(), before, "and the panels are where they were");
    });
}
