// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Editor.Api;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Tests;

/// <summary>A plugin as its writer writes it, for its attributes to be read into a card and its rows found again.</summary>
[EditorPlugin("toy", Title = "Toy")]
[Menu("toys", Title = "Toys", In = Menus.Bar), Menu("more", Title = "More", In = "toys", Group = "z"), Menu("more-play", In = "more", Command = "play")]
[SettingPage("page", Title = "Toys"), Setting("speed", Title = "Speed", Of = SettingShape.Number, Default = "2.5", Least = 0.5, Most = 4, Unit = "m/s", Page = "page"), Setting("on", Default = "true", Page = "page")]
[AssetKind("doll", ".puppet .doll", Types = "Toys.Puppet")]
public sealed class ToyPlugin : EditorPlugin;

[Service]
public sealed class ToyBox
{
    public static int Played;
    private bool _isWound;

    [Command("wind", Title = "Wind up", Keys = "Ctrl+U", In = "toys", Menu = "toys")]
    public void Wind() => _isWound = true;

    [Command("play", Title = "Play", Keys = "P Ctrl+Alt+P", Unlisted = true)]
    public void Play() => Played++;

    /// <summary>What is ticked is known only as the menu is opened.</summary>
    [MenuItems("tunes", In = "more", Group = "b")]
    public IReadOnlyList<MenuItem> Tunes() => [new("Waltz", Wind), new("Polka", Play) { Ticked = _isWound }];

    [CommandState("play")]
    public CommandState CanPlay() => _isWound ? CommandState.CanRun : CommandState.CannotRun;

    [Command("tune.stop", Title = "Stop the tune", Unlisted = true)]
    public void Stop() { }
    [CommandState("tune.stop")]
    public CommandState CanStop() => CommandState.CannotRun | CommandState.Hidden;
}

[FieldView("number", Shape = FieldShape.Number)]
public class ToyNumber : FieldView
{
    public override void Draw(PanelUi ui, string id, FieldRow row) { }
}

[FieldView("slider", Shape = FieldShape.Number, Hint = "range")]
public sealed class ToySlider : ToyNumber;

[FieldView("puppet", Of = "Toys.Puppet")]
public sealed class ToyPuppet : ToyNumber;
[FieldView("wheel", Field = "Toy/wheel Toy/a")]
public sealed class ToyWheel : ToyNumber;

static class RowTests
{
    /// <summary>Puts this very DLL into a folder as a plugin.</summary>
    public static void WriteToy(string folder)
    {
        var plugin = Directory.CreateDirectory(Path.Combine(folder, "toy")).FullName;
        var dll = Path.Combine(plugin, Path.GetFileName(typeof(ToyPlugin).Assembly.Location));
        File.Copy(typeof(ToyPlugin).Assembly.Location, dll);
        CardMaker.Make(dll).Write(Path.Combine(plugin, PluginCard.FileName));
    }

    public static void Run() => Check.InFolder(folder =>
    {
        WriteToy(folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: true)] });
        var commands = new CommandTable(host.Context, () => host.Words);
        commands.Failed += (command, error) => throw new Exception(command.Id, error);

        var wind = commands.Find("toy.wind")!;
        Check.True(wind is { Title: "Wind up", In: "toys" } && wind.Keys.Single() == Chord.Parse("Ctrl+U") && commands.Find("toy.play")!.Unlisted);
        Check.True(!commands.Run("toy.play"), "it is not wound up yet");
        Check.Same(commands.StateOf(commands.Find("toy.tune.stop")!), CommandState.CannotRun | CommandState.Hidden, "one whose id has several parts");
        Check.True(commands.Run("toy.wind") && commands.Run("toy.play"));
        var bar = Menus.Of(Menus.Bar, host.Context, commands, host.Words).Single();
        Check.Same(string.Join(' ', bar.Entries.Select(entry => entry.Title)), "Wind up More");
        Check.True(bar.Entries[1].Entries is [{ Made: null } play, { Made: { } made, StartsGroup: true }, _] && play.Command == commands.Find("toy.play") && host.Context.Make<Func<IReadOnlyList<MenuItem>>>(made)!() is [_, { Title: "Polka", Ticked: true }], "entries that are made as the menu is opened");

        using var settings = new SettingStore();
        settings.Refresh(host.Context, new RowFiles(host), host.Words);
        var speed = settings.Of<double>("toy.speed");
        Check.True(speed is { Value: 2.5, Range: (0.5, 4), Unit: "m/s", Page: "toy.page", Title: "Speed" } && settings.Of<bool>("toy.on").Value);

        var views = new FieldViews(host.Context);
        static FieldDescription Field(string? of, params string[] hints) => new("a", "A", FieldShape.Number, of, null, null, [], hints.ToDictionary(hint => hint, _ => "1"), [], [], null);
        Check.Same(string.Join(' ', ((FieldDescription[])[Field(null), Field(null, "range.minimum"), Field("Toys.Puppet", "range.minimum"), Field(null, "ranged")]).Select(field => views.Of(field)!.GetType().Name)),
            "ToyNumber ToySlider ToyPuppet ToyNumber");
        Check.True(views.Of(Field(null) with { Shape = FieldShape.Text }) is null);
        // A view for one field of a component is asked for its row, and nobody else gets it.
        Check.Same(string.Join(' ', ((string[])["Toy", "Car"]).Select(part => views.Of(new FieldRow(new FieldTests.Settings_(), [], part, Field("Toys.Puppet", "range.minimum")))!.GetType().Name)), "ToyWheel ToyPuppet");
        Check.Same(host.Context.Rows<AssetKindAttribute>().Single().Text("endings"), ".puppet .doll");
        Check.Same(host.Problems.Count, 0);
    });
}
