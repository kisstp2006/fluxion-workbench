// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Commands;

namespace Fluxion.Workbench.Tests;

static class CommandTests
{
    public static void Run() => Check.InFolder(folder =>
    {
        // A plugin of a card alone gives the menus; the commands are added while running.
        var plugin = Path.Combine(folder, "acme");
        Directory.CreateDirectory(plugin);
        File.WriteAllText(Path.Combine(plugin, PluginCard.FileName), """
            { "id": "acme", "rows": [
              { "kind": "menu", "id": "file", "title": "File", "in": "bar", "order": "1" },
              { "kind": "menu", "id": "edit", "title": "Edit", "in": "bar", "order": "2" },
              { "kind": "menu", "id": "recent", "title": "Recent", "in": "file", "group": "a" },
              { "kind": "menu", "id": "again", "in": "again" },
              { "kind": "menu", "id": "save-too", "in": "edit", "command": "save" },
              { "kind": "command", "id": "lost", "title": "Lost", "keys": "Ctrl+L Ctrl+Nix", "menu": "file", "group": "z" } ] }
            """);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: false, Ours: true)] });
        var commands = new CommandTable(host.Context, () => host.Words);
        var failed = new List<string>();
        var done = new List<string>();
        commands.Failed += (command, error) => failed.Add($"{command.Id}: {error.Message}");
        commands.Done += command => done.Add(command.Id);
        var (saved, can) = (0, CommandState.CanRun);
        commands.Add(new("acme.save", "Save", () => saved++) { Menus = ["acme.file"], Group = "a", Asked = () => can });
        using (commands.Add(new("acme.break", "Break", () => throw new InvalidOperationException("broken"))))
            Check.True(!commands.Run("acme.break"));
        Check.True(!commands.Run("acme.break") && !commands.Run("nobody"));
        Check.Same(string.Join('|', failed), "acme.break: broken");
        Check.True(commands.Run("acme.save") && saved == 1);
        can = CommandState.CannotRun | CommandState.Ticked;
        Check.True(!commands.Run("acme.save") && saved == 1);
        Check.Same(string.Join('|', done), "acme.save");
        Check.Same(string.Join(' ', commands.Find("acme.lost")!.Keys), "Ctrl+L");

        // What a menu names is done by the command that does the same in the place in front.
        using (commands.AddAll([new("acme.drop", "Drop", () => { }) { In = "scene" }, new("acme.drop-file", "Drop a file", () => { }) { In = "files", SameAs = "acme.drop" }]))
        {
            var drop = commands.Find("acme.drop")!;
            Check.Same(commands.For(drop, ["files"]).Id, "acme.drop-file");
            Check.Same(commands.For(drop, ["scene", "files"]).Id, "acme.drop");
            Check.Same(commands.For(drop, ["elsewhere"]).Id, "acme.drop");
        }

        // Menus ask in every frame: one that throws then is told of once, and once more only after it was away.
        failed.Clear();
        for (var time = 0; time < 2; time++)
            using (commands.Add(new("acme.unsure", "Unsure", () => { }) { Asked = () => throw new InvalidOperationException("who knows") }))
                for (var frame = 0; frame < 3; frame++) Check.Same(commands.StateOf(commands.Find("acme.unsure")!), CommandState.CannotRun);
        Check.Same(string.Join('|', failed), "acme.unsure: who knows|acme.unsure: who knows");

        // Many come and go at once, and what hears of others is told once.
        var changes = 0;
        commands.Changed += () => changes++;
        var many = commands.AddAll([new("acme.one", "One", () => { }) { Menus = ["acme.recent"] }, new("acme.two", "Two", () => { }) { Menus = ["acme.recent"], Order = 1 }]);
        Check.Same((changes, Short(Menus.Of("acme.file", host.Context, commands, host.Words))), (1, "Recent(One Two) Save / Lost"));
        many.Dispose();
        Check.True(changes == 2 && commands.Find("acme.one") is null);

        // However many are added one after the other, the table and the keys are made once somebody asks.
        var made = 0;
        commands.Following = () =>
        {
            made++;
            return [];
        };
        var keys = new Keys(host.Context, new RowFiles(host), commands, new Settings.SettingStore(null));
        for (var count = 0; count < 50; count++) commands.Add(new($"acme.each.{count}", "Each", () => { }) { Unlisted = true, Keys = count == 7 ? [Chord.Parse("Ctrl+J")] : [] });
        Check.Same(made, 0);
        Check.True(commands.Find("acme.each.49") is not null && commands.Find("acme.each.0") is not null && keys.Map.Of("acme.each.7").Count == 1);
        Check.Same(made, 1);
        commands.Following = null;

        static string Short(IEnumerable<MenuEntry> entries) => string.Join(' ', entries.Select(entry => (entry.StartsGroup ? "/ " : "") + entry.Title + (entry.Entries.Count > 0 ? $"({Short(entry.Entries)})" : "")));
        // The empty ones are left out, and one that stands in itself does no harm.
        Check.Same(Short(Menus.Of(Menus.Bar, host.Context, commands, host.Words)), "File(Save / Lost) Edit(Save)");
        Check.Same(Menus.Of("acme.again", host.Context, commands, host.Words).Count, 0);
    });
}
