// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Platform;
using Fluxion.Workbench;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace WidgetSheet;

/// <summary>A picture with a bar of tools over it, which is moved by dragging and made larger with the wheel.</summary>
[Panel("view", Icon = "Globe", Home = DockHome.Middle)]
public sealed class ViewPanel : Panel
{
    private const int PictureWidth = 320, PictureHeight = 200;

    private PictureId _picture;
    private int _tool = 1;
    private Vector2 _moved, _last;

    public override bool IsChanged => true;

    public override void Draw(PanelUi ui)
    {
        if (_picture.IsNone) _picture = ui.Pictures.Add(Sky(), PictureWidth, PictureHeight);
        using (ui.Bar())
        {
            string[] tools = [Icons.Location, Icons.Move, Icons.Refresh, Icons.ScaleExtend, Icons.GridSmall];
            for (var index = 0; index < tools.Length; index++)
                if (ui.Tool($"tool{index}", tools[index], on: index == _tool, tip: $"Tool {index + 1}")) _tool = index;
            ui.Divider();
            ui.Tool("world", Icons.Globe, "World", raised: true);
            ui.Tool("snap", Icons.Target, "0.25 m", raised: true);
            ui.Tool("angle", Icons.Angle, "15°", raised: true);
            ui.Divider();
            ui.Tool("blocks", Icons.Cubes, "Blocks");
            ui.Spring();
            ui.Tool("flat", Icons.Camera, "3D", raised: true);
        }
        using (ui.DropArea("scene"))
        {
            ui.Picture(_picture, covers: true);
            using (ui.Plate(10, 10))
            {
                ui.Icon(Icons.Camera);
                ui.Text("Free camera");
                ui.Quiet($"{_moved.X:0}, {_moved.Y:0}");
            }
            if (ui.BoxOf("scene") is { } box)
            {
                var middle = new Vector2(box.Width, box.Height) / 2 + _moved;
                ui.Line(middle, middle + new Vector2(90, 0), 2, ui.Shades.X);
                ui.Line(middle, middle + new Vector2(0, -90), 2, ui.Shades.Y);
                ui.Line(middle, middle + new Vector2(-60, 40), 2, ui.Shades.Z);
            }
        }
        if (ui.Drops<string>("scene", out var dropped)) Shell.Notify($"{dropped} was put into the view", NoticeKind.Done);
    }

    public override bool Handle(in PanelInput input)
    {
        var by = input.Pointer - _last;
        _last = input.Pointer;
        if (input is { Kind: PanelInputKind.Pressed or PanelInputKind.Released, Button: MouseButton.Right })
        {
            _drags = input.Kind == PanelInputKind.Pressed;
            return true;
        }
        if (input.Kind != PanelInputKind.Moved || !_drags) return false;
        _moved += by;
        return true;
    }

    private bool _drags;

    /// <summary>A sky over a ground, by its pixels.</summary>
    private static byte[] Sky()
    {
        var pixels = new byte[PictureWidth * PictureHeight * 4];
        for (var y = 0; y < PictureHeight; y++)
            for (var x = 0; x < PictureWidth; x++)
            {
                var down = (float)y / PictureHeight;
                var color = down < 0.55f ? Color.Mix(Color.Hex(0x5E86B8), Color.Hex(0xC9D8E4), down / 0.55f) : Color.Mix(Color.Hex(0x9A9488), Color.Hex(0x5C584F), (down - 0.55f) / 0.45f);
                var at = (y * PictureWidth + x) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = ((byte)(color.R * 255), (byte)(color.G * 255), (byte)(color.B * 255), 255);
            }
        return pixels;
    }
}

/// <summary>Buttons and words of all kinds.</summary>
[Panel("buttons", Icon = "Toggles", Home = DockHome.Middle, Several = true)]
public sealed class ButtonsPanel : Panel
{
    private int _tab, _speed = 3;
    private string _lines = "The first line\nand the second one";

    public override void Draw(PanelUi ui)
    {
        using (ui.Scroll("all"))
        using (ui.Column(padding: 20, gap: 12))
        {
            ui.Title("Buttons and words");
            using (ui.Wrapped(8, 8))
            {
                ui.Button("plain", "Plain");
                ui.Button("main", "The one to press", kind: ButtonKind.Main);
                ui.Button("danger", "Take away", Icons.Trash, ButtonKind.Danger);
                ui.Button("off", "Cannot now", enabled: false);
                if (ui.Button("fail", "Fail")) throw new InvalidOperationException("the button was pressed");
            }
            ui.Heading("Tabs in a page");
            ui.Tabs("tabs", ref _tab, "All", "Models", "Sounds");
            using (ui.Row()) { ui.Badge("Ctrl P"); ui.Badge("new", ui.Shades.OnAccent, ui.Shades.Accent); ui.Spot(ui.Shades.Warning); }
            using (ui.Row(width: 260)) ui.Number("speed", ref _speed, new() { Unit = "rows", Least = 1 });
            using (ui.Row(width: 420)) ui.TextField("lines", ref _lines, new() { Lines = true, Height = 80 });
            ui.Paragraph("Words that go on in a new line where there is no more room for them, as this sentence does as soon as the panel is made narrow enough by dragging the gap beside it.");
            ui.Code("public override void Draw(PanelUi ui) => ui.Text(\"Hello\");");
        }
    }
}

/// <summary>Tiles that can be made larger, as of files.</summary>
[Panel("files", Icon = "FolderClosed", Home = DockHome.Bottom)]
public sealed class FilesPanel : Panel
{
    private const int Count = 400;
    private static readonly string[] Pictures = [Icons.Cube, Icons.Picture, Icons.AudioWave, Icons.Globe, Icons.Code];
    private static readonly string[] Families = ["prefab", "warning", "z", "copy", "done"];

    private double _width = 104;
    private int _picked = 3, _kind;
    private string _wanted = "";

    public override void Draw(PanelUi ui)
    {
        using (ui.Row(36, 8, 10))
        {
            ui.Search("find", ref _wanted, "Search all files", 260);
            ui.Tabs("kinds", ref _kind, "All", "Models", "Pictures", "Sounds");
            ui.Spring();
            using (ui.Row(width: 110)) ui.Track("size", ref _width, 72, 160);
            ui.Tool("import", Icons.Import, "Import", raised: true);
        }
        using (ui.Inset(10, 4, 10, 0, fills: true))
            foreach (var index in ui.Tiles("tiles", Count, (float)_width))
                using (var tile = ui.Tile($"{index}", $"Thing {index + 1}", icon: Pictures[index % Pictures.Length], family: ui.Shades.Theme[Families[index % Families.Length]], picked: index == _picked, width: (float)_width))
                    if (tile.Clicked) _picked = index;
    }
}
