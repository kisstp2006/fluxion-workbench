// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Workbench;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace WidgetSheet;

/// <summary>Fields in cards, as of a thing that is picked.</summary>
[Panel("fields", Icon = "Sliders", Home = DockHome.Right)]
public sealed class FieldsPanel : Panel
{
    private static readonly string[] Kinds = ["Point", "Spot", "Sun"];

    private string _name = "Lamp", _note = "";
    private Vector3 _place = new(12.4f, 4.85f, -3.1f), _turn = new(-90, 0, 0), _size = Vector3.One;
    private Color _color = Color.Hex(0xFFD08A);
    private double _strength = 1200, _reach = 9.5, _cone = 38, _soft = 0.3, _fog = 0.2, _depth = 0.35, _mixed = 1;
    private bool _isOn = true, _lights = true, _shadows = true, _flickers = true, _some;
    private int _kind = 1;
    private string? _sound = "Lamp hum", _switch = "Café switch";

    public override void Draw(PanelUi ui)
    {
        using (ui.Scroll("all"))
        {
            using (ui.Row(42, 8, 10))
            {
                ui.Icon(Icons.Lightbulb);
                ui.TextField("name", ref _name, new() { Strong = true, Height = 26 });
                ui.Switch("on", ref _isOn);
                ui.Mark("lock", Icons.LockOpen);
            }
            using (ui.Row(24, 8, 10))
            {
                ui.Icon(Icons.Cube, ui.Shades.Theme["prefab"]);
                ui.Text("Lamp post", ui.Shades.Theme["prefab"]);
                ui.Quiet("2 things differ");
                ui.Spring();
                ui.WordLink("apply", "Apply...");
            }
            ui.Space(6);
            using (var place = ui.Section("place", "Place", Icons.Move))
                if (place.IsOpen)
                {
                    using (ui.Field("Place", new() { Several = true })) ui.Vector("place", ref _place);
                    using (ui.Field("Turn", new() { Several = true })) ui.Vector("turn", ref _turn, new() { Unit = "°" });
                    using (ui.Field("Scale", new() { Several = true })) ui.Vector("scale", ref _size);
                }
            using (var light = ui.Section("light", "Spot light", Icons.Lightbulb, ref _lights))
                if (light.IsOpen) DrawLight(ui);
            using (var flicker = ui.Section("flicker", "Flicker", Icons.Code, ref _flickers))
                if (flicker.IsOpen) DrawFlicker(ui);
            using (ui.Inset(8, 0, 8, 8)) ui.Button("add", "Add", Icons.Plus, wide: true);
        }
    }

    private void DrawLight(PanelUi ui)
    {
        using (ui.Field("Kind")) ui.Choice("kind", ref _kind, Kinds, [Icons.Lightbulb, Icons.Lightning, Icons.Sun]);
        using (ui.Field("Colour")) ui.ColorField("colour", ref _color);
        using (ui.Field("Strength", new() { Changed = _strength != 800, Mark = ui.Shades.Theme["prefab"], Tip = "How much light it gives in all directions" })) ui.Slider("strength", ref _strength, 0, 2600, new() { Unit = "lm" });
        if (ui.WantsReset) _strength = 800;
        using (ui.Field("Reach", new() { Mark = ui.Shades.Theme["prefab"] })) ui.Number("reach", ref _reach, new() { Unit = "m", Least = 0 });
        using (ui.Field("Cone")) ui.Slider("cone", ref _cone, 1, 90, new() { Unit = "°", Step = 1 });
        using (ui.Field("Soft edge")) ui.Slider("soft", ref _soft, 0, 1);
        using (ui.Field("Shadows")) ui.Tick("shadows", ref _shadows, "on");
        using (ui.Field("Lights the fog")) ui.Slider("fog", ref _fog, 0, 1);
        if (!ui.Fold("more", "More (3)", opens: true)) return;
        using (ui.Field("Mixed number")) if (ui.Number("mixed", ref _mixed, new() { Mixed = !_some })) _some = true;
        using (ui.Field("Mixed tick")) ui.Tick("some", ref _some, "some", mixed: !_some);
        using (ui.Field("Note")) ui.TextField("note", ref _note, new() { Hint = "write something" });
    }

    private void DrawFlicker(PanelUi ui)
    {
        using (ui.Field("Depth")) ui.Slider("depth", ref _depth, 0, 1);
        using (ui.Field("Sound")) Linked(ui, "sound", ref _sound, Icons.AudioWave);
        using (ui.Field("Turned off by")) Linked(ui, "switch", ref _switch, Icons.Door, missing: true);
        using (ui.Inset(10, 5, 10, 5)) ui.WordLink("code", "Flicker.cs", Icons.External);
    }

    private static void Linked(PanelUi ui, string id, ref string? name, string icon, bool missing = false)
    {
        if (ui.Link(id, name, icon, missing, empty: "Nothing yet") == LinkAct.Clear) name = null;
        if (ui.Drops<string>(id, out var dropped)) name = dropped;
    }
}
