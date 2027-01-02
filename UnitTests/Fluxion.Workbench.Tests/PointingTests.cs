// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>The ring that shows where something is, and what the handbook is asked for.</summary>
static class PointingTests
{
    private const string Toy = "toy", Page = Toy + ".page", Lamp = Page + "#lamp", Away = Page + "#away";
    private const int TallEnough = 3000;

    public static void Run() => Check.InFolder(folder =>
    {
        var plugins = Path.Combine(folder, "plugins");
        PluginWaysTests.Add(plugins, new()
        {
            Id = Toy, Rows = [new("panel", Page, typeof(ThingRoom).FullName!, new Dictionary<string, string> { ["title"] = "Page", ["icon"] = "cube", ["home"] = "Middle" }, null, null)],
        });
        using var shell = new Shell(new ShellOptions
        {
            Title = "Test", Offscreen = true, Software = true, Width = 900, Height = 600, UserFolder = Path.Combine(folder, "user"), Plugins = new() { Folders = [new(plugins, FromSource: true, Ours: true)] },
        });
        shell.Open(Page);
        Frames();
        Check.Same(string.Join(' ', shell.SubjectsNow), "component/Lamp panel/" + Page, "what the handbook is asked for");

        var plain = Picture.Of(shell, "pointing-before");
        shell.PointedAt = Lamp;
        Frames();
        Check.True(shell.IsPointedAtSeen, "the lamp is seen");
        var ringed = Picture.Of(shell, "pointing");
        var box = shell.Ui.BoxOfOwner(Lamp)!.Value.Box;
        var (middle, above) = ((int)(box.X + box.Width / 2), (int)box.Y - 3);
        Check.True((ringed[middle, above] - plain[middle, above]).Length() > 0.3f, "a ring is round it");
        Check.True((ringed[middle, (int)(box.Y + box.Height / 2)] - plain[middle, (int)(box.Y + box.Height / 2)]).Length() < 0.01f, "and nothing is over it");

        shell.PointedAt = Away;
        Frames();
        Check.True(!shell.IsPointedAtSeen, "what is scrolled away has no ring");
        shell.PointedAt = "nobody.knows";
        Frames();
        Check.True(!shell.IsPointedAtSeen, "nor has what is not there");

        shell.PointedAt = null;
        shell.PointerMoved(box.X + 4, box.Y + 4);
        Frames();
        Check.Same(shell.UnderPointer?.Id, Lamp, "what is under the pointer");

        void Frames()
        {
            for (var frame = 0; frame < 3; frame++) shell.Frame();
        }
    });

    public sealed class ThingRoom : Panel
    {
        public override IReadOnlyList<string> Subjects => ["component/Lamp"];

        public override void Draw(PanelUi ui)
        {
            using var scroll = ui.Scroll("things", padding: 40);
            ui.Button("lamp", "Lamp");
            ui.IsOf("lamp", Lamp, "Lamp");
            ui.Space(TallEnough);
            ui.Button("away", "Away");
            ui.IsOf("away", Away, "Away");
        }
    }
}
