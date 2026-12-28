// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>What a panel draws by itself: shapes that are turned.</summary>
static class OwnDrawingTests
{
    private const string Id = "test.own";
    private const float Reach = 20, Step = 50;

    /// <summary>White shapes on black, each in the middle of a square.</summary>
    private sealed class Shapes : Panel, IOwnDrawing
    {
        public static readonly Action<OwnPass, Vector2>[] All =
        [
            static (pass, middle) => pass.Diamond(middle, 12, Color.White),
            static (pass, middle) => pass.Diamond(middle, 7, Color.White),
            static (pass, middle) => pass.Line(middle - new Vector2(15, 9), middle + new Vector2(15, 9), 2, Color.White),
            static (pass, middle) => pass.Line(middle - new Vector2(-4, 16), middle + new Vector2(-4, 16), 1, Color.White),
            static (pass, middle) => pass.Line(middle - new Vector2(15, 0.3f), middle + new Vector2(15, -0.3f), 1, Color.White),
            static (pass, middle) => pass.Line(middle, middle, 2, Color.White),
        ];

        public override void Draw(PanelUi ui) { using (ui.Own("own", this)) { } }

        void IOwnDrawing.Draw(OwnPass pass)
        {
            pass.Fill(new Box { Width = pass.Size.X, Height = pass.Size.Y }, Color.Black);
            for (var shape = 0; shape < All.Length; shape++) All[shape](pass, MiddleOf(shape));
        }

        public static Vector2 MiddleOf(int shape) => new(Step * (shape + 1), Step);
    }

    public static void Run() => Check.InFolder(folder =>
    {
        foreach (var scale in (float[])[1, 1.5f, 2])
        {
            using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 500, Height = 300, Scale = scale, UserFolder = folder });
            var panel = new Shapes();
            shell.AddPanel(Id, "Eye", () => panel);
            var layout = new DockLayout();
            layout.Open(Id);
            shell.UseLayout(layout);
            for (var frame = 0; frame < 3; frame++) shell.Frame();
            AreSmooth(shell, panel, scale);
        }
    });

    private static void AreSmooth(Shell shell, Panel panel, float scale)
    {
        var picture = Picture.Of(shell, $"own-shapes-{scale}");
        Vector2 corner;
        using (shell.Ui.Scope(panel.Tab.Key)) corner = shell.Ui.BoxOf("own") is { } box ? new(box.X, box.Y) : throw new Exception("nothing was drawn");

        // How many pixels a shape covers, each by its share, is how large it is; at its edge it covers a part of them.
        Covers(0, 12 * 12 / 2, "a diamond of 12");
        Covers(1, 7 * 7 / 2f, "a diamond of 7");
        Covers(2, 2 * new Vector2(30, 18).Length(), "a slanted line");
        Covers(3, new Vector2(8, 32).Length(), "a thin steep one");
        Covers(4, 30 * MathF.Round(scale) / scale, "one that is nearly level, in whole pixels");
        Covers(5, 0, "one that goes nowhere");
        // A diamond is the same on all sides, and its corners are where they are to be.
        var (middleX, middleY, half) = ((int)MathF.Round((corner.X + Step) * scale), (int)MathF.Round((corner.Y + Step) * scale), (int)(6 * scale));
        for (var away = 0; away < half; away++)
            for (var down = 0; down < half; down++)
            {
                var here = picture[middleX + away, middleY + down].X;
                Check.True(MathF.Abs(here - picture[middleX - 1 - away, middleY + down].X) < 0.05f && MathF.Abs(here - picture[middleX + down, middleY - 1 - away].X) < 0.05f, $"the same on all sides at {away}, {down}");
                Check.True(away + down + 1 > half - 2 || here > 0.95f, $"full inside at {away}, {down}: {here}");
                Check.True(away + down + 1 < half + 2 || here < 0.05f, $"nothing outside at {away}, {down}: {here}");
            }

        void Covers(int shape, float wanted, string what)
        {
            var middle = (corner + Shapes.MiddleOf(shape)) * scale;
            var (covered, isPartly) = (0f, 0);
            for (var y = (int)(middle.Y - Reach * scale); y < middle.Y + Reach * scale; y++)
                for (var x = (int)(middle.X - Reach * scale); x < middle.X + Reach * scale; x++)
                {
                    var share = picture[x, y].X;
                    covered += share;
                    if (share is > 0.05f and < 0.95f) isPartly++;
                }
            covered /= scale * scale;
            Check.True(MathF.Abs(covered - wanted) <= MathF.Max(1.5f, wanted * 0.1f), $"{what} covers {covered:0.0} of {wanted:0.0} at a scale of {scale}");
            Check.True(wanted == 0 || shape == 4 || isPartly > 8, $"{what} has soft edges at a scale of {scale}: {isPartly}");
        }
    }
}
