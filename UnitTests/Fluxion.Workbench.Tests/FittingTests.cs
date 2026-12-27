// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Tests;

/// <summary>What the window does where words have little room: in a narrow panel, and in a language with long ones.</summary>
static class FittingTests
{
    private const string Narrow = "test.narrow", Beside = "test.beside", Third = "test.third", Middle = "test.middle";
    private const string LongName = "How far it shines round", ShortName = "Power", TipTitle = "Tip";

    private sealed class Fields : Panel
    {
        public double Few = 5, Many = 5;
        public string Name = LongName;
        public float NameWidth, NameRoom, Top, FewWidth, ManyWidth, ShortStart, LongStart;
        public override string Title => "A panel of a long title";

        public override void Draw(PanelUi ui)
        {
            using (ui.Field(ShortName, new() { Tip = TipTitle })) ui.Slider("few", ref Few, 0, 10);
            using (ui.Field(Name)) ui.Slider("many", ref Many, 0, 10_000_000, new() { Unit = "lm" });
            (NameWidth, NameRoom) = (ui.WidthOf(Name), ui.BoxOf(NameOf(ui, Name))?.Width ?? 0);
            (FewWidth, ManyWidth) = (ui.BoxOf("few")?.Width ?? 0, ui.BoxOf("many")?.Width ?? 0);
            Top = ui.BoxOf(NameOf(ui, ShortName)) is { } box ? box.Y + box.Height / 2 : 0;
            (ShortStart, LongStart) = (End(ui, ShortName), End(ui, Name));
        }

        private static ulong NameOf(PanelUi ui, string name) => PanelUi.Sub(PanelUi.Sub(ui.IdOf(name), PanelUi.FieldLine), 1);
        private static float End(PanelUi ui, string name) => ui.BoxOf(NameOf(ui, name)) is { } box ? box.X + box.Width : 0;
    }

    private sealed class Titled(string title) : Panel
    {
        public override string Title => title;
        public override void Draw(PanelUi ui) { }
    }

    /// <summary>Capital letters, whose feet stand on the line, plain and as the name of a key.</summary>
    private sealed class Line : Panel
    {
        public const int Room = 40, Height = 28;
        public override string Title => "Line";

        public override void Draw(PanelUi ui)
        {
            using var row = ui.Row(Height, gap: 0);
            using (ui.Row(width: Room)) ui.Text("HHH", ui.Shades.Text);
            using (ui.Row(width: Room)) ui.Badge("HHH", ui.Shades.Text);
        }
    }

    /// <summary>The name of a key stands on the line of the words around it, at each size of the window.</summary>
    private static void OneLine(string folder)
    {
        foreach (var scale in (float[])[1, 1.25f, 1.5f, 2])
        {
            using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 600, Height = 300, Scale = scale, UserFolder = folder });
            shell.AddPanel(Middle, "Eye", () => new Line());
            var layout = new DockLayout();
            layout.Open(Middle, DockHome.Middle);
            shell.UseLayout(layout);
            for (var frame = 0; frame < 4; frame++) shell.Frame();
            var file = Path.Combine(folder, "line.png");
            shell.SavePicture(file);
            var shown = Fluxion.Image.Image.Decode(File.ReadAllBytes(file));
            var panel = shell.Ui.BoxOf("panel." + Middle)!.Value;
            Check.True(FeetFrom(panel.X) > 0, "the words are seen");
            Check.Same(FeetFrom(panel.X + Line.Room), FeetFrom(panel.X), $"the line of a key's name at a scale of {scale}");

            // The lowest row in which there is a bright pixel.
            int FeetFrom(float left)
            {
                const int Bright = 150;
                var feet = 0;
                for (var y = (int)(panel.Y * scale); y < (int)((panel.Y + Line.Height) * scale); y++)
                    for (var x = (int)(left * scale); x < (int)((left + Line.Room) * scale); x++)
                        if (shown.Pixels[(int)(y * shown.Width + x) * 4] > Bright) feet = y;
                return feet;
            }
        }
    }

    public static void Run() => Check.InFolder(folder =>
    {
        OneLine(folder);
        // The letters that were typed are found in a name as they are matched.
        Check.Same(string.Join(' ', QuickMatch.Places("lam", "Street Lamp")), "7 8 9");
        Check.Same(string.Join(' ', QuickMatch.Places("sl", "Street Lamp")), "0 7");
        Check.Same(QuickMatch.Places("xy", "Street Lamp").Count, 0);
        Check.Same(QuickMatch.Places("", "Street Lamp").Count, 0);

        // A picture made small has the mean of its pixels, and what is clear gives it no colour.
        byte[] pixels = [200, 0, 0, 255, 100, 0, 0, 255, 0, 250, 0, 0, 0, 0, 60, 255];
        Check.Same(string.Join(' ', PictureStore.Shrunk(pixels, 4, 1, 2, 1)), "150 0 0 255 0 0 60 127");

        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1500, Height = 700, UserFolder = folder });
        var fields = new Fields();
        shell.AddPanel(Narrow, "Cube", () => fields);
        shell.AddPanel(Beside, "Globe", () => new Titled("Another of a long title"));
        shell.AddPanel(Third, "Film", () => new Titled("The third of a long title"));
        shell.AddPanel(Middle, "Eye", () => new Titled("Middle"));
        var layout = new DockLayout();
        layout.Open(Middle, DockHome.Middle);
        foreach (var id in (string[])[Narrow, Beside, Third]) layout.Open(id, DockHome.Right);
        layout.Activate(layout.Find(Narrow)!);
        shell.UseLayout(layout);
        Settle();

        // The names have the room of the longest, all alike.
        Check.True(fields.NameRoom >= fields.NameWidth, $"a name of {fields.NameWidth} has {fields.NameRoom}");
        Check.Same(fields.ShortStart, fields.LongStart);
        Check.True(fields.ManyWidth > fields.FewWidth && (fields.ManyWidth - fields.FewWidth) % 16 == 0, "the fields of numbers have few widths");

        // Where all titles have no room, the tab in front has its own whole, and the others show their icons.
        foreach (var (id, whole) in ((string, bool)[])[(Narrow, true), (Beside, false), (Third, false)])
        {
            var tab = shell.Layout.Find(id)!;
            Check.Same(tab.IsActive, whole);
            Check.True(shell.Ui.BoxOf("tab." + tab.Key)!.Value.Width is var width && (whole ? width > shell.Ui.WidthOf(fields.Title) + 30 : width < 40), $"{id} is {width} wide");
        }

        // What is behind a question says nothing of itself.
        shell.PointerMoved(fields.ShortStart - 4, fields.Top);
        Settle();
        Check.True(shell.Ui.HasTip, "a name says what it is");
        var answer = shell.Ask(new("Sure?", null, "No", "Yes"));
        Settle();
        Check.True(!shell.Ui.HasTip && !answer.IsCompleted, "nothing behind a question does");
        shell.KeyTurned(Platform.Key.Escape, Platform.KeyAction.Press);
        Settle();

        // The theme's own accent is known though another was chosen.
        var own = shell.Looks.Theme.Accent;
        shell.Settings.Of<string>(Looks.AccentSetting).Set("#FF0000");
        Check.True(shell.Looks.Theme.Accent != own && shell.Looks.AsItComes.Accent == own);

        void Settle()
        {
            for (var turn = 0; turn < 4; turn++) shell.Frame();
        }
    });
}
