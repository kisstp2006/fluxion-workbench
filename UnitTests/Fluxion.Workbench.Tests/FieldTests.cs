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
        while (scene.Undo()) { }
        Check.Same(Encoding.UTF8.GetString(scene.File.ToBytes()), Text);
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
