// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>Things that have one id by mistake are found, as the pointer would light all of them up.</summary>
static class SharedIdTests
{
    private const string Cards = "test.cards";
    private const float Side = 60;

    private sealed class Two(bool areApart) : Panel
    {
        public override string Title => "Two";

        public override void Draw(PanelUi ui)
        {
            foreach (var name in (string[])["one", "other"])
                using (areApart ? ui.Scope(name) : default)
                using (ui.Card("picture", Side, Side)) { }
        }
    }

    public static void Run() => Check.InFolder(folder =>
    {
        Check.Same(string.Join(", ", Told(areApart: false, folder)), $"{typeof(Two).FullName}.Draw", "cards of one id are told of once, by who draws them");
        Check.Same(string.Join(", ", Told(areApart: true, folder)), "", "cards that are apart");
    });

    private static List<string> Told(bool areApart, string folder)
    {
        List<string> told = [];
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 300, Height = 200, UserFolder = folder, TellsSharedIds = told.Add });
        shell.AddPanel(Cards, "Eye", () => new Two(areApart));
        var layout = new DockLayout();
        layout.Open(Cards, DockHome.Middle);
        shell.UseLayout(layout);
        for (var frame = 0; frame < 3; frame++)
        {
            shell.Redraw();
            shell.Frame();
        }
        return told;
    }
}
