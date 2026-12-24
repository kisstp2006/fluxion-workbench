// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Editor.Api;
using Fluxion.Plugins.Scripting;
using Fluxion.SceneText;

namespace Fluxion.Workbench.Tests;

static class FieldTests
{
    private const string Room = "11111111-1111-4111-8111-111111111111", One = "22222222-2222-4222-8222-222222222222", Two = "33333333-3333-4333-8333-333333333333";
    private static readonly string Text = $$"""
        {
          "fluxion_scene": 3,
          "entities": [
            { "uuid": "{{Room}}", "name": "Room" },
            { "uuid": "{{One}}", "parent": "{{Room}}", "name": "One", "Transform2D": { "x": 10 }, "Lamp": { "power": 500 } },
            { "uuid": "{{Two}}", "parent": "{{One}}", "name": "Two", "Transform2D": { "x": 10.0, "y": 4 }, "Lamp": { "power": 900, "inner": { "size": 2 } } }
          ]
        }
        """;

    public static void Run()
    {
        ReadsAndWrites();
        PicksTopmost();
        foreach (var (name, title) in ((string, string)[])[("MaxSpeed", "Max speed"), ("max_speed", "Max speed"), ("_isOn", "Is on"), ("UVScale", "UVScale"), ("X", "X"), ("", "")]) Check.Same(FieldRow.TitleOf(name), title);
    }

    private static FieldDescription Field(string key, FieldShape shape, string? standard, Dictionary<string, string>? hints = null, params FieldDescription[] fields) =>
        new(key, key, shape, null, standard, null, [], hints ?? [], [], fields, null);

    private static void ReadsAndWrites()
    {
        var scene = new Scene_(Text);
        Guid[] both = [new(One), new(Two)];
        var place = Field("x, y", FieldShape.Vector, """{"x":0,"y":0}""");
        var row = new FieldRow(scene, both, "Transform2D", place);
        Check.True(row.Value is { IsMixed: true, IsWritten: true });
        Check.Same(row.ValueOn(new(One)), """{"x":10,"y":0}""");
        Check.True(!new FieldRow(scene, both, "Transform2D", Field("x", FieldShape.Number, "0")).Value.IsMixed, "10 is 10.0");

        // Only the number that is another is written.
        row.Set("""{"x":10,"y":4}""", "move");
        Check.Same(scene.File.Find(new(One))!.Json("Transform2D"), """{ "x": 10, "y": 4 }""");
        Check.Same(scene.File.Find(new(Two))!.Json("Transform2D"), """{ "x": 10.0, "y": 4 }""");
        Check.True(!new FieldRow(scene, both, "Transform2D", place).Value.IsMixed);

        var power = new FieldRow(scene, both, "Lamp", Field("power", FieldShape.Number, "800", new() { ["range.minimum"] = "0", ["range.maximum"] = "1000", ["unit"] = "lm" }));
        Check.True(power is { Least: 0, Most: 1000, Step: null, Unit: "lm", Shown: 1 } && power.Has("range") && !power.Has("ran"));
        string?[] from = [.. both.Select(power.ValueOn)];
        using (var edit = scene.Edit("drag"))
        {
            power.MoveBy(edit, from, 50);
            power.MoveBy(edit, from, 200.5);
            edit.Commit();
        }
        Check.Same(string.Join(' ', both.Select(power.ValueOn)), "700.5 1000");
        using (var edit = scene.Edit("put back"))
        {
            power.PutBack(edit);
            edit.Commit();
        }
        power = new(scene, both, "Lamp", power.Field);
        Check.Same(power.Value, new("800", false, false));

        var inner = new FieldRow(scene, both, "Lamp", Field("inner", FieldShape.Group, "{}", null, Field("size", FieldShape.Number, "1"))).Inner().Single();
        Check.Same(inner.ValueOn(new(One)) + inner.ValueOn(new(Two)), "12");
        ChangesNumbersOfVectors(scene, both);
        ChangesLists(scene, both);
        while (scene.Undo()) { }
        Check.Same(Encoding.UTF8.GetString(scene.File.ToBytes()), Text);
    }

    private static void InStep(Scene_ scene, Action<ISceneEdit> act)
    {
        using var edit = scene.Edit("step");
        act(edit);
        edit.Commit();
    }

    /// <summary>One number of several entities' vectors is changed, and what they differ by in the others is kept.</summary>
    private static void ChangesNumbersOfVectors(Scene_ scene, Guid[] both)
    {
        InStep(scene, edit =>
        {
            edit.Set(both[0], "Transform2D", """{ "x": 1, "y": 2 }""");
            edit.Set(both[1], "Transform2D", """{ "x": 5, "y": 7 }""");
            edit.Set(both[1], "Lamp/way", "[1, 2, 3]");
        });
        var place = new FieldRow(scene, both, "Transform2D", Field("x, y", FieldShape.Vector, """{"x":0,"y":0}"""));
        InStep(scene, edit => place.SetNumber(edit, 0, 3));
        Check.Same(string.Join(' ', both.Select(place.ValueOn)), """{"x":3,"y":2} {"x":3,"y":7}""");
        Check.True(!place.IsMixedAt(0) && place.IsMixedAt(1));
        string?[] from = [.. both.Select(place.ValueOn)];
        InStep(scene, edit =>
        {
            place.MoveBy(edit, from, 10, index: 1);
            place.MoveBy(edit, from, 0.5, index: 1);
        });
        Check.Same(string.Join(' ', both.Select(place.ValueOn)), """{"x":3,"y":2.5} {"x":3,"y":7.5}""");
        var way = new FieldRow(scene, both, "Lamp", Field("way", FieldShape.Vector, "[0,0,0]"));
        InStep(scene, edit => way.SetNumber(edit, 2, 9));
        Check.Same(string.Join(' ', both.Select(entity => way.ValueOn(entity)!.Replace(" ", ""))), "[0,0,9] [1,2,9]");
        foreach (var (number, json) in ((double, string)[])[(16777217, "16777217"), (-0.0, "0"), (0.1f, "0.1"), (double.NaN, "0"), (double.PositiveInfinity, "3.4028235E+38"), (1e20, "1E+20")]) Check.Same(FieldRow.Json(number), json);
    }

    /// <summary>Items are changed, added, moved and taken out, also where the scene leaves the list to the code.</summary>
    private static void ChangesLists(Scene_ scene, Guid[] both)
    {
        var list = new FieldRow(scene, both, "Lamp", Field("steps", FieldShape.List, "[4,5]") with { Item = Field("", FieldShape.Whole, null) });
        string Now() => string.Join(' ', both.Select(entity => list.ValueOn(entity)!.Replace(" ", "")));
        Check.Same(string.Join(' ', list.Items().Select(item => item.Value.Json)), "4 5");
        InStep(scene, edit => list.Items()[1].Set(edit, both[1], "6"));
        Check.Same(Now(), "[4,5] [4,6]");
        Check.True(list.Items()[1].Value.IsMixed && !list.Items()[0].Value.IsMixed);
        InStep(scene, edit => list.AddItem(edit));
        InStep(scene, edit => list.MoveItem(edit, 0, 2));
        Check.Same(Now(), "[5,5,4] [6,6,4]");
        InStep(scene, edit => list.RemoveItem(edit, 0));
        Check.Same(Now(), "[5,4] [6,4]");

        var spots = new FieldRow(scene, both, "Lamp", Field("spots", FieldShape.List, """[{"size":3}]""") with { Item = Field("", FieldShape.Group, null, null, Field("size", FieldShape.Number, null)) });
        var size = spots.Items().Single().Inner().Single();
        Check.Same(size.Value.Json, "3");
        InStep(scene, edit => size.Set(edit, "8"));
        InStep(scene, edit => spots.AddItem(edit));
        Check.Same(string.Join(' ', spots.Items().Select(spot => spot.Inner().Single().Value.Json)), "8 8");
    }

    private static void PicksTopmost()
    {
        var scene = new Scene_(Text);
        scene.Selection.Set(new Guid(Two), new Guid(One));
        Check.Same(scene.Selection.Topmost(scene.File).Single(), new Guid(One));
        scene.Selection.Toggle(new(One));
        Check.Same(scene.Selection.Topmost(scene.File).Single(), new Guid(Two));
        scene.Selection.Add(new(Room));
        Check.Same(scene.Selection.Main, new Guid(Room));
        scene.Selection.Clear();
        Check.True(scene.Selection.Entities.Count == 0 && scene.Selection.Main is null);
    }

    /// <summary>A scene of its text alone.</summary>
    private sealed class Scene_(string text) : ISceneDocument
    {
        public SceneFile File { get; } = SceneFile.Read(Encoding.UTF8.GetBytes(text), "test");
        public ISelection Selection { get; } = new Picked();
        public string Path => File.Name;
        public string Title => File.Name;
        public bool IsChanged => File.History.CanUndo;
        public string? NextUndo => File.History.NextUndo;
        public string? NextRedo => File.History.NextRedo;
        public GameWorld World => throw new NotSupportedException();
        public IReadOnlyList<SceneProblem> Problems => [];
        public bool Undo() => File.History.Undo() is not null;
        public bool Redo() => File.History.Redo() is not null;
        public void Save() { }
        public ISceneEdit Edit(string name) => new Edit_(File.Edit(name));
        public Entity InWorld(Guid entity) => default;
        public Guid? Of(EntityId entity) => null;
        public event Action? Changed { add { } remove { } }
        public event Action<SceneChange>? SceneChanged { add { } remove { } }
    }

    private sealed class Edit_(SceneEdit edit) : ISceneEdit
    {
        public void Set(Guid entity, string path, string json) => edit.Set(entity, path, json);
        public void Remove(Guid entity, string path) => edit.Remove(entity, path);
        public IReadOnlyList<Guid> Add(string json, Guid? parent, Guid? after) => edit.Add(json, parent, after);
        public void Delete(Guid entity) => edit.Delete(entity);
        public void Move(Guid entity, Guid? parent, Guid? after) => edit.Move(entity, parent, after);
        public SceneStep? Commit() => edit.Commit();
        public void Cancel() => edit.Cancel();
        public void Dispose() => edit.Dispose();
    }

    private sealed class Picked : ISelection
    {
        public IReadOnlyList<Guid> Entities { get; private set; } = [];
        public bool Contains(Guid entity) => Entities.Contains(entity);
        public void Set(params IEnumerable<Guid> entities)
        {
            Entities = [.. entities.Distinct()];
            Changed?.Invoke();
        }
        public event Action? Changed;
    }
}
