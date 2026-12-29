// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Editor.Api;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>A sound as it is drawn: where it begins and ends, over and over, moved, and far larger than what is in sight.</summary>
static class WaveTests
{
    private const string Id = "test.waves";
    private const int RowHeight = 40, Rows = 5, Wide = 480, Moved = 60;

    /// <summary>Two seconds: silent for the first, all the way up for half a second and half way down for the rest.</summary>
    private sealed class Steps : IWaveform
    {
        public const float Up = 1, Down = -0.5f;
        public int Asked;
        public double Seconds => 2;
        public double KnownTo { get; set; } = 2;
        public bool IsWhole => true;
        public string? Fault => null;
        public int Channels => 1;
        public int SampleRate => 48000;

        public void Look(double from, double each, Span<WaveStretch> into)
        {
            Asked += into.Length;
            for (var index = 0; index < into.Length; index++) into[index] = (from + (index + 0.5) * each) switch { < 1 or >= 2 => default, < 1.5 => new(0, Up), _ => new(Down, 0) };
        }
    }

    private sealed class Drawn(Steps wave) : Panel, IOwnDrawing
    {
        public override void Draw(PanelUi ui) { using (ui.Own("own", this)) { } }

        void IOwnDrawing.Draw(OwnPass pass)
        {
            pass.Fill(new Box { Width = pass.Size.X, Height = pass.Size.Y }, Color.Black);
            wave.KnownTo = 2;
            wave.Draw(pass, Row(0, 0, Wide), 0, 2, Color.White);
            wave.Draw(pass, Row(1, -Moved, Wide), 0, 2, Color.White);
            wave.Draw(pass, Row(2, 0, Wide), -1, 3, Color.White);
            wave.Draw(pass, Row(3, 0, Wide), 0, 4, Color.White, loops: true);
            wave.Asked = 0;
            wave.Draw(pass, Row(4, -1_000_000, 2_000_000), 0, 2, Color.White);
        }

        private static Box Row(int row, float x, float width) => new() { X = x, Y = row * RowHeight, Width = width, Height = RowHeight };
    }

    public static void Run() => Check.InFolder(folder =>
    {
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 700, Height = 400, Scale = 1, UserFolder = folder });
        Check.True(!shell.HasWindow, "a shell without a window says so");
        var wave = new Steps();
        var panel = new Drawn(wave);
        shell.AddPanel(Id, "Eye", () => panel);
        var layout = new DockLayout();
        layout.Open(Id);
        shell.UseLayout(layout);
        for (var frame = 0; frame < 3; frame++) shell.Frame();
        var picture = Picture.Of(shell, "waves");
        var place = OwnDrawingTests.PlaceOf(shell, panel);
        var (left, top) = ((int)MathF.Round(place.X), (int)MathF.Round(place.Y));

        // How much of a column is filled above the middle and below it, by the most of the three that a bar and what is between two take up.
        (float Above, float Below) At(int row, int x)
        {
            (float Above, float Below) most = default;
            for (var column = x; column < x + 3; column++)
            {
                (float Above, float Below) here = default;
                for (var y = 0; y < RowHeight / 2; y++)
                {
                    here.Above += picture[left + column, top + row * RowHeight + y].X;
                    here.Below += picture[left + column, top + row * RowHeight + RowHeight / 2 + y].X;
                }
                most = (MathF.Max(most.Above, here.Above), MathF.Max(most.Below, here.Below));
            }
            return most;
        }

        void Is(int row, int x, float above, float below, string what)
        {
            var (up, down) = At(row, x);
            Check.True(MathF.Abs(up - above) <= 1 && MathF.Abs(down - below) <= 1, $"{what}: {up:0.0} above and {down:0.0} below, not {above} and {below}");
        }

        const float High = RowHeight / 2 * Steps.Up, Low = RowHeight / 2 * -Steps.Down;
        Is(0, 60, 0.5f, 0.5f, "silence is a thin line");
        Is(0, 300, High, 0, "what goes up");
        Is(0, 420, 0, Low, "what goes down");
        for (var x = 0; x < Wide - Moved; x++)
            for (var y = 0; y < RowHeight; y += 5)
                Check.True(MathF.Abs(picture[left + x + Moved, top + y].X - picture[left + x, top + RowHeight + y].X) < 0.02f, $"moved to the side it is the same at {x}, {y}");
        Is(2, 60, 0, 0, "nothing before its start");
        Is(2, 270, High, 0, "a second in");
        Is(2, 420, 0, 0, "nothing past its end");
        Is(3, 150, High, 0, "the first time round");
        Is(3, 390, High, 0, "and the second");
        Is(3, 270, 0.5f, 0.5f, "which begins as the first");
        Check.True(wave.Asked is > 0 and < 400, $"only what is in sight is looked at: {wave.Asked}");
    });
}
