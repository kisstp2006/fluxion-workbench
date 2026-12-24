// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Tests;

/// <summary>The files that come along, read through their plugin as a program does.</summary>
static class DataTests
{
    public static void Run() => Check.InFolder(folder =>
    {
        using var host = PluginHost.Start(new() { Folders = [new(Path.Combine(AppContext.BaseDirectory, "Basics"), FromSource: false, Ours: true)], Language = "hu" });
        Check.True(host.Problems.Count == 0 && host.Order.Started.Count == 1);
        Check.Same(string.Join(' ', host.Words.Missing("hu")), "fluxion.title");
        var files = new RowFiles(host);
        using var settings = new SettingStore(Path.Combine(folder, "settings.json"));
        settings.Refresh(host.Context, files, host.Words);
        Check.Same(settings.Problems.Count(), 0);
        Check.Same(settings.Find(Looks.TintSetting)!.Title, "Szín a háttérben");
        Check.Same(settings.Find(Looks.RoomSetting)!.Choices[0], new("compact", "Sűrű, 20 px"));
        Check.Same(settings.Find(Looks.TintSetting)!.Page, "fluxion.look");

        var looks = new Looks(host.Context, files, settings);
        Check.Same(looks.All.Count(), 4);
        Check.Same(looks.Theme.Tint, 50.0);
        settings.Of<string>(Looks.ThemeSetting).Set("fluxion.high-contrast");
        Check.Same(looks.Theme.Tint, 0.0);
        settings.Of<int>(Looks.TintSetting).Set(30);
        settings.Of<int>(Looks.ScaleSetting).Set(200);
        settings.Of<string>(Looks.AccentSetting).Set("#FF9E58");
        Check.Same(looks.Theme.Tint, 30.0);
        Check.Same(looks.Theme.Pixels(Size.Row), 48);
        Check.Same(looks.Theme.Accent.ToHex(), "#ff9e58");
        foreach (var row in looks.All) looks.Preview(row.Id);
        Check.Same(looks.Problems.Count, 0);

        var commands = new CommandTable(host.Context, () => host.Words);
        var usersKeys = Path.Combine(folder, "keys.json");
        var keys = new Keys(host.Context, files, commands, settings, usersKeys);
        foreach (var row in keys.All)
        {
            settings.Of<string>(Keys.SetSetting).Set(row.Id);
            Check.True(keys.Problems.Count == 0 && keys.Map.Clashes.Count == 0, $"{row.Id}: {string.Join(' ', keys.Map.Clashes)}");
            Check.Same(keys.Map.Find(Chord.Parse("Ctrl+S"), "scene"), "fluxion.documents.save");
        }
        settings.Of<string>(Keys.SetSetting).Set("fluxion.keys-blender");
        Check.Same(keys.Map.Find(Chord.Parse("G"), "view", "scene"), "fluxion.view.move");
        Check.Same(keys.Map.Find(Chord.Parse("E"), "view", "scene"), null);
        keys.Give("fluxion.view.move", "view", Chord.Parse("M"));
        Check.Same(new Keys(host.Context, files, commands, settings, usersKeys).Map.Find(Chord.Parse("M"), "view"), "fluxion.view.move");
        keys.PutBack("fluxion.view.move");
        Check.Same(keys.Map.Shown("fluxion.view.move"), "G");

        // Broken by hand: the last good keys count on, and the file is put aside rather than lost.
        keys.Give("fluxion.view.move", "view", Chord.Parse("M"));
        File.WriteAllText(usersKeys, "{ \"keys\": { \"view\": { \"fluxion.view.turn\": \"N\", ");
        keys.Refresh();
        Check.True(keys.Problems.Count == 1 && keys.Map.Shown("fluxion.view.move") == "M");
        keys.Give("fluxion.view.scale", "view", Chord.Parse("K"));
        Check.True(keys.Problems.Count == 0 && File.ReadAllText(usersKeys + ".broken").Contains("fluxion.view.turn"));
        Check.Same(KeySet.Parse(File.ReadAllText(usersKeys)).Entries.Count, 2);

        foreach (var row in host.Context.Rows<LayoutAttribute>())
        {
            var layout = DockLayout.FromJson(File.ReadAllText(files.PathOf(row)!));
            Check.True(layout.Stacks.Count(stack => stack.Home == DockHome.Middle && stack.Stays) == 1, row.Id);
        }
    });
}
