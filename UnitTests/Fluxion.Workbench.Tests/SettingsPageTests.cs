// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Platform;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Tests;

/// <summary>A page that belongs to another, is switched on and off as a whole, and has something of its own beside it.</summary>
[SettingPage("drums", Title = "Drums", Under = "page", Switch = "drums-on")]
[Setting("drums-on", Title = "Drums", Default = "true", Page = "drums", Order = 1)]
[Setting("drums-loud", Title = "Loud", Default = "false", Page = "drums", Order = 2)]
[Setting("drums-sound", Title = "Sound", Of = SettingShape.Choice, Default = "dull", Choices = "dull bright", AsButtons = true, Page = "drums", Order = 3)]
public static class ToyDrums
{
    [SettingAside("drums")]
    public static void Beside(PanelUi ui)
    {
        using (ui.Row(width: 100)) ui.Button("beat", "Beat");
    }
}

static class SettingsPageTests
{
    private const string Page = "toy.drums";

    public static void Run() => Check.InFolder(folder =>
    {
        var plugins = Path.Combine(folder, "plugins");
        Directory.CreateDirectory(Path.Combine(plugins, "toy", "words"));
        File.WriteAllText(Path.Combine(plugins, "toy", "words", "en.json"), """{ "drums-loud.says": "Wakes the neighbours", "drums.tip": "What the drums do." }""");
        // The plugin's card tells of the words that are there when it is made.
        RowTests.WriteToy(plugins);
        using var shell = new Shell(new ShellOptions
        {
            Title = "Test", Offscreen = true, Software = true, Width = 1700, Height = 900, UserFolder = Path.Combine(folder, "user"), Plugins = new() { Folders = [new(plugins, FromSource: true, Ours: false)] },
        });
        var (isOn, sound) = (shell.Settings.Of<bool>("toy.drums-on"), shell.Settings.Of<string>("toy.drums-sound"));
        Check.True(shell.Settings.Of<bool>("toy.drums-loud").Says == "Wakes the neighbours" && isOn.Says is null && sound.AsButtons);

        shell.ShowSettings(Page);
        Frames(shell);
        var (above, below) = (At(shell, "page.toy.page"), At(shell, "page." + Page));
        Check.True(below.Y > above.Y && below.Y < above.Y + 2 * above.Height, "it stands right below the page it belongs to");
        Check.True(Find(shell, "toy.drums-on", "value") is null, "what switches the page is not among its settings");
        Check.True(Asides(shell).Any(id => Find(shell, id, "beat") is not null), "its own part stands beside it");

        Click(shell, At(shell, "all"));
        Check.True(!isOn.Value && shell.Settings.PlaceOf(isOn) == SettingPlace.User, "switched off beside the title");
        Click(shell, At(shell, "toy.drums-sound", "value", "Bright"));
        Check.Same(sound.Value, "bright");
        // The one that is chosen stays so.
        Click(shell, At(shell, "toy.drums-sound", "value", "Bright"));
        Check.Same(sound.Value, "bright");

        shell.ShowSettings("toy.page");
        Frames(shell);
        Check.True(Find(shell, "all") is null && Asides(shell).All(id => Find(shell, id, "beat") is null), "another page has neither");
        WordsAsPictures(shell);
    });

    /// <summary>Words for a drawing of one's own: all of their pixels are in the picture, and the middle of capitals is known.</summary>
    private static void WordsAsPictures(Shell shell)
    {
        var (small, large) = (shell.Fonts.PictureOf("FRONT", 12), shell.Fonts.PictureOf("FRONT", 48));
        Check.True(large.Width > 3 * small.Width && large.Height > 3 * small.Height, $"{small.Width}×{small.Height} and {large.Width}×{large.Height}");
        foreach (var word in new[] { small, large })
        {
            Check.Same(word.Pixels.Length, word.Width * word.Height * 4);
            var rows = Enumerable.Range(0, word.Height).Where(row => Enumerable.Range(0, word.Width).Any(column => word.Pixels[(row * word.Width + column) * 4 + 3] > 127)).ToArray();
            Check.True(MathF.Abs((rows[0] + rows[^1] + 1) / 2f - word.Middle) <= 1, $"capitals from {rows[0]} to {rows[^1]} have their middle at {word.Middle}");
        }
        var empty = shell.Fonts.PictureOf("", 12);
        Check.True(empty is { Width: > 0, Height: > 0 }, "no words are still a picture");
    }

    private static IEnumerable<string> Asides(Shell shell) => shell.Editor.Rows<SettingAsideAttribute>().Select(row => row.Id);

    private static Box At(Shell shell, params string[] path) => Find(shell, path) ?? throw new Exception($"no {string.Join('/', path)}");

    private static Box? Find(Shell shell, params string[] path)
    {
        using var panel = shell.Ui.Scope(shell.PanelAtFront!.Tab.Key);
        return Inside(0);

        Box? Inside(int at)
        {
            if (at == path.Length - 1) return shell.Ui.BoxOf(path[at]);
            using var scope = shell.Ui.Scope(path[at]);
            return Inside(at + 1);
        }
    }

    private static void Click(Shell shell, Box box)
    {
        shell.PointerMoved(box.X + box.Width / 2, box.Y + box.Height / 2);
        shell.Frame();
        foreach (var isDown in new[] { true, false })
        {
            shell.PointerButton(MouseButton.Left, isDown);
            shell.Frame();
        }
        Frames(shell);
    }

    private static void Frames(Shell shell)
    {
        for (var count = 0; count < 3; count++) shell.Frame();
    }
}
