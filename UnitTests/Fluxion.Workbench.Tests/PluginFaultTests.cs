// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Tests;

/// <summary>What a plugin of a stranger does wrong in each place where the window calls it.</summary>
[Words("piglish", "xx", Title = "Piglish")]
public sealed class ToyFaults
{
    [SettingField("speed")]
    public static void DrawSpeed(PanelUi ui, Setting setting, SettingPlace place)
    {
        // It leaves something open when it throws.
        ui.Row();
        throw new InvalidOperationException("the field failed");
    }

    [SettingPart("page")]
    public static void DrawPart(PanelUi ui) => throw new InvalidOperationException("the part failed");

    [SettingPart("page", Order = 1)]
    public static void DrawGoodPart(PanelUi ui)
    {
        using (ui.Row(width: 100)) ui.Button("good", "Good");
    }

    [NothingOpen("nothing", Order = 1)]
    public static void DrawNothing(PanelUi ui) => throw new InvalidOperationException("the ways to begin failed");

    [NothingOpen("ways", Order = 2)]
    public static void DrawWays(PanelUi ui)
    {
        using (ui.Row(width: 100)) ui.Button("ways", "Ways");
    }

    [Command("burst", Title = "Burst")]
    public static void Burst() => throw new InvalidOperationException("the command failed");

    [MenuItems("burst-tunes", In = "more", Group = "c")]
    public static IReadOnlyList<MenuItem> BurstTunes() => throw new InvalidOperationException("the tunes failed");
}

[Panel("doll-room", Title = "Doll", Icon = "cube")]
public class DollPanel : Panel
{
    public override void Draw(PanelUi ui) => ui.Text("Doll");
}

[Panel("new-doll", Title = "New doll"), Replaces("toy.doll-room")]
public sealed class NewDollPanel : DollPanel;

[Panel("burst-doll", Title = "Burst doll")]
public sealed class BurstDollPanel : Panel
{
    public override void Draw(PanelUi ui) => throw new InvalidOperationException("the doll burst");
}

static class PluginFaultTests
{
    private const string Toy = "toy", Doll = "toy.doll-room", BurstDoll = "toy.burst-doll";

    public static void Run() => Check.InFolder(folder =>
    {
        var plugins = Path.Combine(folder, "plugins");
        RowTests.WriteToy(plugins);
        var user = Path.Combine(folder, "user");
        using (var shell = Opened(plugins, user))
        {
            Nothing(shell);
            Settings(shell);
            Faults(shell);
            Replaced(shell);
            Off(shell);
        }
        // It was off since the start: its card alone tells what its panel is called.
        using (var again = Opened(plugins, user))
        {
            Frames(again);
            Check.True(again.Editor.FindRow(Doll) is null && again.Layout.Of(Doll).Any());
            Check.Same(again.TitleOfPlugin(Toy), "Toy");
            again.SwitchPlugin(Toy, on: true);
            Frames(again);
            Check.True(again.Open(Doll)?.GetType().Name == nameof(NewDollPanel), "it is there again");
        }
    });

    private static Shell Opened(string plugins, string user) => new(new ShellOptions
    {
        Title = "Test", Offscreen = true, Software = true, Width = 1400, Height = 900, UserFolder = user, Plugins = new() { Folders = [new(plugins, FromSource: true, Ours: false)] },
    });

    /// <summary>Where one that fails would stand in the middle comes the next.</summary>
    private static void Nothing(Shell shell)
    {
        foreach (var tab in shell.Layout.Tabs.ToArray()) shell.CloseTab(tab);
        Frames(shell);
        Check.Same(string.Join(", ", shell.Notices), "Error in plugin Toy: the ways to begin failed");
        using (shell.Ui.Scope("toy.ways")) Check.True(shell.Ui.BoxOf("ways") is not null, "the next one stands there");
        shell.PutAway(shell.Notices.Single());
    }

    private static void Settings(Shell shell)
    {
        shell.Commands.Run(Shell.SettingsCommand);
        Frames(shell);
        var panel = (Pages.SettingsPanel)shell.PanelAtFront!;
        Check.Same(panel.Save(), "fluxion.general", "the pages of a stranger do not open first");
        shell.ShowSettings("toy.page");
        Frames(shell);
        Check.True(shell.Ui.BoxOf("panel." + Pages.SettingsPanel.Id) is not null);
        using (shell.Ui.Scope(panel.Tab.Key))
        {
            using (shell.Ui.Scope("toy.speed")) Check.True(shell.Ui.BoxOf("value") is not null, "the usual field stands in the place of one that fails");
        }
        Check.Same(string.Join(", ", shell.Notices), "Several errors in plugin Toy. Last: the part failed", "a plugin has one notice, however many faults");
        Check.Same(shell.Plugins.Problems.Count, 3, "each is told of once, however often the page is drawn");
        shell.PutAway(shell.Notices.Single());
        Frames(shell);
        Check.Same(shell.Notices.Count(), 0, "what failed is left out from then on");
        shell.CloseTab(panel.Tab);
    }

    private static void Faults(Shell shell)
    {
        Check.True(!shell.Commands.Run("toy.burst"));
        Check.Same(string.Join(", ", shell.Notices), "Error in plugin Toy: Burst failed: the command failed");
        shell.PutAway(shell.Notices.Single());
        for (var time = 0; time < 2; time++) Check.Same(string.Join(' ', shell.MenuOf("toy.more").Select(static item => (item.StartsGroup ? "/ " : "") + item.Title)), "Play / Waltz Polka", "the menu has what others give it");
        Check.Same(string.Join(", ", shell.Notices), "Error in plugin Toy: the tunes failed", "and what fails is told of once");
        shell.PutAway(shell.Notices.Single());
        shell.Open(BurstDoll);
        Frames(shell);
        Check.True(shell.Layout.Find(BurstDoll) is { } tab && InPanel(shell, tab, "off") && InPanel(shell, tab, "again"), "a panel that fails can be made anew, or its plugin switched off");
        shell.CloseTab(shell.Layout.Find(BurstDoll)!);
    }

    /// <summary>The tabs of a panel are its own, whoever gives it.</summary>
    private static void Replaced(Shell shell)
    {
        Check.True(shell.Open(Doll)!.GetType().Name == nameof(NewDollPanel));
        shell.Open("toy.new-doll");
        Frames(shell);
        Check.Same(shell.Layout.Tabs.Count(tab => tab.Panel.StartsWith(Toy, StringComparison.Ordinal)), 1, "one panel by both of its names");
        Check.True(shell.Layout.Of(Doll).Any() && shell.PanelPlace("toy.new-doll") == Doll);
        // A layout that was kept while the other name counted.
        var layout = new DockLayout();
        layout.Open("toy.new-doll");
        shell.UseLayout(layout);
        Frames(shell);
        Check.True(shell.Layout.Of(Doll).Any());
        // And one that a file has, as a person keeps it under a name.
        layout = new();
        layout.Open("toy.new-doll");
        shell.Arrange(layout);
        Frames(shell);
        Check.True(shell.Layout.Of(Doll).Any() && !shell.Layout.Of("toy.new-doll").Any(), "a panel stands under the name of its place");
    }

    private static void Off(Shell shell)
    {
        shell.SwitchPlugin(Toy, on: false);
        Frames(shell);
        Check.True(shell.Layout.Find(Doll) is { } tab && InPanel(shell, tab, "on"), "the plugin of a panel that is gone can be switched on where it was");
        Check.Same(shell.Plugins.Problems.Count, 0);
    }

    private static bool InPanel(Shell shell, DockTab tab, string id)
    {
        using var scope = shell.Ui.Scope(tab.Key);
        return shell.Ui.BoxOf(id) is not null;
    }

    private static void Frames(Shell shell)
    {
        for (var count = 0; count < 3; count++) shell.Frame();
    }
}
