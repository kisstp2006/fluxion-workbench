// SPDX-License-Identifier: MIT OR Apache-2.0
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
