// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Tests;

static class SettingTests
{
    private enum Fruit { Apple, Pear }

    public static void Run()
    {
        Check.InFolder(NearestWins);
        Check.InFolder(SeesOutsideChanges);
        Check.InFolder(LivesWithBrokenFiles);
        Check.InFolder(LosesNothingToAnotherWindow);
        Check.InFolder(FollowsItsRow);
        Check.InFolder(HadAnotherId);
    }

    private static void NearestWins(string folder)
    {
        var (user, project) = (Path.Combine(folder, "user.json"), Path.Combine(folder, "project.json"));
        using var store = new SettingStore(user);
        var lines = new Setting<int>("view.lines", 3) { Range = (1, 20) };
        var fruit = new Setting<Fruit>("a.fruit", Fruit.Apple);
        var colour = new Setting<Color>("a.colour", Color.White);
        Check.Same(lines.Value, 3);
        store.Add(lines);
        store.Add(fruit);
        store.Add(colour);
        var told = new List<string>();
        store.Changed += setting => told.Add(setting.Id);
        lines.Set(5);
        Check.Same(File.ReadAllText(user), "{\n  \"view.lines\": 5\n}\n");
        Check.Same(store.PlaceOf(lines), SettingPlace.User);
        store.OpenProject(project);
        lines.Set(5, SettingPlace.Project);
        // It is so already: nothing is written.
        Check.True(!File.Exists(project));
        lines.Set(8, SettingPlace.Project);
        Check.Same(store.PlaceOf(lines), SettingPlace.Project);
        Check.Same(lines.Value, 8);
        // The user's own value goes on behind the project's.
        lines.Set(6);
        Check.Same(lines.Value, 8);
        store.OpenProject(null);
        Check.Same(lines.Value, 6);
        lines.Set(3);
        Check.Same(File.ReadAllText(user), "{}\n");
        fruit.Set(Fruit.Pear);
        colour.Set(Color.Hex(0x2FD0C2));
        Check.Same(string.Join(' ', told), "view.lines view.lines view.lines view.lines a.fruit a.colour");
        Check.True(File.ReadAllText(user).Contains("\"a.colour\": \"#2fd0c2\"") && File.ReadAllText(user).Contains("\"a.fruit\": \"Pear\""));
        store.PutBack(fruit);
        Check.Same(fruit.Value, Fruit.Apple);
        Check.Throws<KeyNotFoundException>(() => store.Of<string>("view.lines"));
        Check.Same(store.ValueOf("nobody.gives", 7), 7);
    }

    private static void SeesOutsideChanges(string folder)
    {
        var user = Path.Combine(folder, "user.json");
        using var store = new SettingStore(user);
        var lines = new Setting<int>("view.lines", 3) { Range = (1, 20) };
        store.Add(lines);
        using var touched = new ManualResetEventSlim();
        store.FileTouched += touched.Set;
        Check.True(!store.ReadChanges());
        File.WriteAllText(user, """{ "view.lines": 90, "plugin.that-is-off": [1, 2], }""");
        Check.True(touched.Wait(TimeSpan.FromSeconds(5)), "the change is seen");
        for (var tries = 0; lines.Value == 3 && tries < 100; tries++)
        {
            store.ReadChanges();
            Thread.Sleep(10);
        }
        // Kept within what it may be, and what is not known is kept too.
        Check.Same(lines.Value, 20);
        lines.Set(4);
        Check.Same(SettingText(user), """{"plugin.that-is-off":[1,2],"view.lines":4}""");
    }

    private static void LosesNothingToAnotherWindow(string folder)
    {
        // The folder is not there before the first choice, and is watched from then on.
        var user = Path.Combine(folder, "own", "user.json");
        using var one = new SettingStore(user);
        using var other = new SettingStore(user);
        Setting<int> lines = new("a.lines", 1), rows = new("b.rows", 1), otherLines = new("a.lines", 1);
        one.Add(lines);
        other.Add(rows);
        other.Add(otherLines);
        lines.Set(5);
        rows.Set(7);
        Check.Same(SettingText(user), """{"a.lines":5,"b.rows":7}""");
        Check.Same(otherLines.Value, 5);
        lines.Set(6);
        for (var tries = 0; otherLines.Value == 5 && tries < 300; tries++)
        {
            other.ReadChanges();
            Thread.Sleep(10);
        }
        Check.Same(otherLines.Value, 6);

        // A file that is closed to us is told of and not written over, and the choice counts meanwhile.
        using (new FileStream(user, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            lines.Set(9);
            Check.True(lines.Value == 9 && one.Problems.Any());
        }
        Check.Same(SettingText(user), """{"a.lines":6,"b.rows":7}""");
        lines.Set(8);
        Check.True(!one.Problems.Any());
        Check.Same(SettingText(user), """{"a.lines":8,"b.rows":7}""");
        Check.Same(Directory.GetFiles(Path.GetDirectoryName(user)!).Length, 1);
    }

    /// <summary>A plugin that was made anew says something else of its setting; what is chosen stays.</summary>
    private static void FollowsItsRow(string folder)
    {
        using var store = new SettingStore(Path.Combine(folder, "user.json"));
        void Read(string title, int most)
        {
            var plugin = Directory.CreateDirectory(Path.Combine(folder, "plugins", "acme")).FullName;
            File.WriteAllText(Path.Combine(plugin, PluginCard.FileName), $$"""{ "id": "acme", "rows": [{ "kind": "setting", "id": "size", "of": "Whole", "default": "3", "title": "{{title}}", "most": "{{most}}" }, { "kind": "setting", "id": "on", "default": "true" }] }""");
            using var host = PluginHost.Start(new() { Folders = [new(Path.Combine(folder, "plugins"), FromSource: false, Ours: true)] });
            store.Refresh(host.Context, new RowFiles(host), host.Words);
        }
        Read("Size", 90);
        store.Of<int>("acme.size").Set(50);
        var on = store.Find("acme.on");
        Read("Girth", 40);
        Check.True(store.Of<int>("acme.size") is { Title: "Girth", Value: 40 });
        Check.True(ReferenceEquals(on, store.Find("acme.on")));
    }

    /// <summary>A setting that moved to another plugin keeps what was chosen for it, which is written under its new id with the next change.</summary>
    private static void HadAnotherId(string folder)
    {
        var user = Path.Combine(folder, "user.json");
        File.WriteAllText(user, """{ "old.size": 5, "old.rows": 6, "new.rows": 7 }""");
        var before = File.ReadAllText(user);
        var plugin = Directory.CreateDirectory(Path.Combine(folder, "plugins", "new")).FullName;
        File.WriteAllText(Path.Combine(plugin, PluginCard.FileName), """{ "id": "new", "rows": [{ "kind": "setting", "id": "size", "of": "Whole", "default": "3", "formerly": "old.size" }, { "kind": "setting", "id": "rows", "of": "Whole", "default": "3", "formerly": "old.rows" }] }""");
        using var host = PluginHost.Start(new() { Folders = [new(Path.Combine(folder, "plugins"), FromSource: false, Ours: true)] });
        using var store = new SettingStore(user);
        store.Refresh(host.Context, new RowFiles(host), host.Words);
        Check.Same(store.Of<int>("new.size").Value, 5, "what was chosen under the old id counts");
        Check.Same(store.Of<int>("new.rows").Value, 7, "what was chosen under the new one goes before it");
        Check.Same(File.ReadAllText(user), before, "nothing is written for that alone");
        store.Of<int>("new.size").Set(8);
        Check.Same(SettingText(user), """{"new.rows":7,"new.size":8}""");
    }

    private static string SettingText(string file) => File.ReadAllText(file).Replace("\n", "").Replace(" ", "");

    private static void LivesWithBrokenFiles(string folder)
    {
        var user = Path.Combine(folder, "user.json");
        File.WriteAllText(user, """{ "a.on": "perhaps", "b.fruit": "Plum" }""");
        using var store = new SettingStore(user);
        var on = new Setting<bool>("a.on", true);
        store.Add(on);
        store.Add(new Setting<Fruit>("b.fruit", Fruit.Pear));
        Check.Same(on.Value, true);
        Check.Same(string.Join(' ', store.Problems.Select(problem => problem.Id)), "a.on b.fruit");
        File.WriteAllText(user, "{ \"a.on\": fal");
        var broken = new SettingStore(user);
        broken.Add(on = new("a.on", true));
        Check.True(broken.Problems.Single().Message.Length > 0);
        on.Set(false);
        Check.True(File.Exists(user + ".broken") && !broken.Problems.Any());
        broken.Dispose();
    }
}
