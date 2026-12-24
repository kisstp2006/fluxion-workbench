// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Workbench;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace WidgetSheet;

/// <summary>A tree with a field to search in, whose rows can be picked, folded and dragged.</summary>
[Panel("things", Icon = "Hierarchy", Home = DockHome.Left)]
public sealed class ThingsPanel : Panel
{
    private sealed record Thing(string Name, int Depth, string Icon, bool HasChildren = false, bool FromPrefab = false, bool IsHidden = false, string? Count = null);

    private static readonly Thing[] Things =
    [
        new("Street", 0, Icons.Globe, true), new("Sun", 1, Icons.Sun), new("Sky and fog", 1, Icons.Cloud), new("Buildings", 1, Icons.FolderClosed, true, Count: "42"), new("Street lamps", 1, Icons.FolderOpen, true),
        new("Lamp post 1", 2, Icons.Cube, true, true), new("Lamp post 2", 2, Icons.Cube, true, true), new("Post", 3, Icons.Cylinder), new("Lamp", 3, Icons.Lightbulb), new("Hum", 3, Icons.Speaker),
        new("Lamp post 3", 2, Icons.Cube, true, true), new("Awning", 1, Icons.Cube), new("Door", 1, Icons.Door), new("Player start", 1, Icons.User), new("Opening shot", 1, Icons.Camera), new("Ivy", 1, Icons.Crop, IsHidden: true),
    ];

    private readonly HashSet<string> _folded = ["Buildings", "Lamp post 1", "Lamp post 3"];
    private string _picked = "Lamp", _wanted = "";

    public override IReadOnlyList<(string Keys, string Does)> Hints => [(Shell.Words["sheet.hint.drag"], Shell.Words["sheet.hint.move"]), ("Ctrl", Shell.Words["sheet.hint.more"])];

    public override void Draw(PanelUi ui)
    {
        using (ui.Row(37, padding: 6))
        {
            ui.Search("find", ref _wanted, Shell.Words["sheet.filter"]);
            if (ui.Tool("add", Icons.Plus, raised: true, tip: Shell.Words["sheet.add"])) Shell.Notify("+");
        }
        using (ui.Scroll("tree"))
        {
            var foldedAt = int.MaxValue;
            foreach (var thing in Things)
            {
                if (thing.Depth > foldedAt) continue;
                foldedAt = _folded.Contains(thing.Name) && thing.HasChildren ? thing.Depth : int.MaxValue;
                if (_wanted.Length > 0 && !thing.Name.Contains(_wanted, StringComparison.CurrentCultureIgnoreCase)) continue;
                DrawThing(ui, thing);
            }
        }
    }

    private void DrawThing(PanelUi ui, Thing thing)
    {
        using var row = ui.TreeRow(thing.Name, thing.Name, new()
        {
            Depth = thing.Depth, HasChildren = thing.HasChildren, IsOpen = !_folded.Contains(thing.Name), IsPicked = thing.Name == _picked, Icon = thing.Icon, IsDim = thing.IsHidden,
            Color = thing.FromPrefab ? ui.Shades.Theme["prefab"] : null, IconColor = thing.FromPrefab ? ui.Shades.Theme["prefab"] : null,
        });
        if (thing.Count is not null) ui.Text(thing.Count, ui.Shades.Off);
        if (thing.IsHidden) ui.Mark(thing.Name + ".eye", Icons.EyeNo, ui.Shades.Off);
        else if (row.IsPointedAt || thing.Name == _picked) ui.Mark(thing.Name + ".eye", Icons.Eye);
        if (row.Toggled && !_folded.Remove(thing.Name)) _folded.Add(thing.Name);
        if (row.Clicked) _picked = thing.Name;
        if (row.RightClicked) ui.ShowMenu([new("Rename", () => { }) { Icon = Icons.Write, Keys = "F2" }, new("Delete", () => { }) { Icon = Icons.Trash, IsDanger = true, StartsGroup = true, Keys = "Del" }]);
        ui.Drags(thing.Name, () => thing.Name, thing.Name, thing.Icon);
    }
}

/// <summary>A list of a hundred thousand rows, of which only those in sight are drawn.</summary>
[Panel("rows", Icon = "List", Home = DockHome.Left)]
public sealed class RowsPanel : Panel
{
    private const int Count = 100_000;
    private int _picked = 3;

    public override string Title => $"{Shell.Words["sheet.rows.title"]} ({Count:N0})";

    public override void Draw(PanelUi ui)
    {
        foreach (var index in ui.Rows("all", Count))
            using (var row = ui.ListRow($"{index}", index == _picked))
            {
                ui.Icon(Icons.Document);
                ui.Fitting($"Row {index + 1}");
                if (row.Clicked) _picked = index;
            }
    }
}
