// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json.Nodes;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Editor.Api;
using Fluxion.Plugins.Scripting;
using Fluxion.SceneText;
using SceneChange = Fluxion.Editor.Api.SceneChange;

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
        AsksUnlikeOnes();
        ReadsPartsAtOnce();
        PicksTopmost();
        ReadsBelow();
        SaysMoreOfAssets();
        TellsWhatIsUsed();
        TakesAnyKey();
        WritesLetters();
        ListsParts();
        foreach (var (name, title) in ((string, string)[])[("MaxSpeed", "Max speed"), ("max_speed", "Max speed"), ("_isOn", "Is on"), ("UVScale", "UVScale"), ("X", "X"), ("Max Speed", "Max Speed"), ("On/off", "On/off"), ("", "")]) Check.Same(FieldRow.TitleOf(name), title);
    }

    private static FieldDescription Field(string key, FieldShape shape, string? standard, Dictionary<string, string>? hints = null, params FieldDescription[] fields) =>
        new(key, key, shape, null, standard, null, [], hints ?? [], [], fields, null);

    /// <summary>Of many things only those that are written otherwise are read, and a row says and writes the same for all.</summary>
    private static void AsksUnlikeOnes()
    {
        var keys = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
        string[] lamps = ["{ \"power\": 5 }", "{ \"power\": 5 }", "{ \"power\": 5.0 }", "{ \"power\": 5 }", "{ \"power\": 7 }", "{ \"power\": 7 }"];
        var scene = new Scene_("{ \"fluxion_scene\": 3, \"entities\": [" + string.Join(", ", keys.Select((key, index) => $"{{ \"uuid\": \"{key}\", \"Lamp\": {lamps[index]} }}")) + "] }");
        var onAll = new PartOnMany(scene, keys, "Lamp");
        Check.Same(string.Join(' ', onAll.Unlike), $"{keys[0]} {keys[2]} {keys[4]}");
        var power = Field("power", FieldShape.Number, "1");
        foreach (var count in (int[])[1, 2, 4, 6])
        {
            Guid[] some = [.. keys.Take(count)];
            Check.Same(new FieldRow(scene, some, "Lamp", power, new PartOnMany(scene, some, "Lamp")).Value, new FieldRow(scene, some, "Lamp", power).Value);
        }
        new FieldRow(scene, keys, "Lamp", power, onAll).Set("9", "all");
        Check.True(keys.All(key => scene.File.Find(key)!.Json("Lamp/power") == "9"), "all are written");
        Check.Same(new PartOnMany(scene, keys, "Lamp").Unlike.Count, 1);
    }

    /// <summary>What is found in one going over is what each thing says when it is asked, however its part is written.</summary>
    private static void ReadsPartsAtOnce()
    {
        string[] lamps =
        [
            "{}", "{ \"power\": 5 }", "{ \"power\": 5.0, \"place\": [1, 2] }", "{ \"place\": [1,2], \"power\": 5 }", "{ \"power\": 1 }", "{ \"former\": 3 }",
            "{ \"power\": 4, \"power\": 5 }", "{ \"p\\u006fwer\": 5 }", "{ /* said */ \"power\": 5, }", "[1]", "{ \"a/b\": 2, \"place\": { \"x\": 1 } }",
        ];
        FieldDescription[] fields =
        [
            Field("power", FieldShape.Number, "1"), Field("power", FieldShape.Number, null), Field("place", FieldShape.Vector, "[0, 0]"), Field("a/b", FieldShape.Number, null),
            Field("power", FieldShape.Number, "1") with { FormerNames = ["Former"] }, Field("x, y", FieldShape.Vector, "{\"x\":0,\"y\":0}"), Field("none", FieldShape.Number, "2"),
        ];
        for (var first = 0; first < lamps.Length; first++)
            for (var second = 0; second < lamps.Length; second++)
                for (var third = 0; third < lamps.Length; third++)
                {
                    string[] some = [lamps[first], lamps[second], lamps[third]];
                    var keys = some.Select(_ => Guid.NewGuid()).ToArray();
                    var scene = new Scene_("{ \"fluxion_scene\": 3, \"entities\": [" + string.Join(", ", keys.Select((key, index) => $"{{ \"uuid\": \"{key}\", \"Lamp\": {some[index]} }}")) + "] }");
                    var part = new PartOnMany(scene, keys, "Lamp");
                    foreach (var field in fields)
                    {
                        var (atOnce, asked) = (new FieldRow(scene, keys, "Lamp", field, part), new FieldRow(scene, keys, "Lamp", field));
                        Check.Same($"{string.Join(' ', some)} {field.Key}: {atOnce.Value}", $"{string.Join(' ', some)} {field.Key}: {asked.Value}");
                        for (var number = 0; number < 2; number++) Check.Same(atOnce.IsMixedAt(number), asked.IsMixedAt(number));
                    }
                }
    }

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
        // An angle and how fast one turns are both kept in radians, and both are shown in degrees.
        foreach (var unit in (string[])["°", "°/s"])
            Check.True(Math.Abs(new FieldRow(scene, both, "Lamp", Field("turning", FieldShape.Number, "0", new() { ["unit"] = unit })).Shown - 180 / Math.PI) < 1e-9, unit);
        Check.Same(new FieldRow(scene, both, "Lamp", Field("turning", FieldShape.Number, "0", new() { ["unit"] = "°", [FieldRow.HeldAsShown] = "true" })).Shown, 1.0, "unless whoever describes it keeps it in degrees");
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
        TakesItsOwnKind(scene, both);
        ChangesNumbersOfVectors(scene, both);
        ChangesLists(scene, both);
        KeepsColours(scene, both);
        TakesFormerNames(scene, both);
        BeginsItems(scene, both);
        while (scene.Undo()) { }
        Check.Same(Encoding.UTF8.GetString(scene.File.ToBytes()), Text);
    }

    /// <summary>What is on the clipboard may be anything: a field is offered only what it can hold.</summary>
    private static void TakesItsOwnKind(Scene_ scene, Guid[] both)
    {
        (FieldShape Shape, string Taken)[] kinds = [(FieldShape.Switch, "true"), (FieldShape.Whole, "3"), (FieldShape.Number, "2.5"), (FieldShape.Text, "\"a\""), (FieldShape.Vector, "{\"x\":1}"), (FieldShape.List, "[1]"), (FieldShape.Group, "{}")];
        foreach (var (shape, own) in kinds)
        {
            var row = new FieldRow(scene, both, "Lamp", Field("any", shape, own));
            Check.True(row.Takes(JsonNode.Parse(own)) && !row.Takes(null), shape.ToString());
            Check.Same(row.Takes(JsonNode.Parse("true")), shape == FieldShape.Switch, shape.ToString());
            Check.Same(row.Takes(JsonNode.Parse("\"a\"")), shape == FieldShape.Text, shape.ToString());
        }
        Check.True(new FieldRow(scene, both, "Lamp", Field("picture", FieldShape.Asset, "null")).Takes(null), "an asset may be none");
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

    /// <summary>A script's colour is written with the names of the code, a component's with small ones.</summary>
    private static void KeepsColours(Scene_ scene, Guid[] both)
    {
        var ofScript = new FieldRow(scene, both, "scripts/0", Field("Glow", FieldShape.Colour, null));
        Check.Same(string.Join("", ofScript.ColourKeys), "RGBA");
        InStep(scene, edit => edit.Set(both[0], "scripts", """[{ "type": "Lamp" }]"""));
        InStep(scene, edit => new FieldRow(scene, [both[0]], "scripts/0", ofScript.Field).SetNumber(edit, 1, 0.5));
        Check.Same(scene.File.Find(both[0])!.Json("scripts/0/Glow")?.Replace(" ", ""), """{"R":1,"G":0.5,"B":1,"A":1}""");
        Check.Same(string.Join("", new FieldRow(scene, both, "Lamp", Field("color", FieldShape.Colour, """{"r":1,"g":1,"b":1,"a":1}""")).ColourKeys), "rgba");
        Check.Same(string.Join("", new FieldRow(scene, both, "scripts/0", Field("Odd", FieldShape.Colour, """{"r":1,"g":1,"b":1,"a":1}""")).ColourKeys), "rgba");
    }

    /// <summary>What stands under a name the field had is its value, and moves to the one it has when it is changed, with what is in it.</summary>
    private static void TakesFormerNames(Scene_ scene, Guid[] both)
    {
        InStep(scene, edit =>
        {
            edit.Set(both[0], "Lamp/old_glow", "3");
            edit.Set(both[0], "Lamp/old_steps", "[1, 2]");
        });
        var glow = new FieldRow(scene, both, "Lamp", Field("glow", FieldShape.Number, "1") with { Member = "Glow", FormerNames = ["OldGlow"] });
        Check.True(glow.Value is { Json: "3", IsWritten: true, IsMixed: true } && glow.Origin == FieldOrigin.Own);
        InStep(scene, edit => glow.Set(edit, both[0], "4"));
        Check.True(scene.File.Find(both[0])!.Json("Lamp/old_glow") is null && glow.ValueOn(both[0]) == "4");
        InStep(scene, edit => edit.Set(both[0], "Lamp/old_glow", "3"));
        InStep(scene, glow.PutBack);
        Check.Same(glow.ValueOn(both[0]), "1");

        var steps = new FieldRow(scene, [both[0]], "Lamp", Field("steps2", FieldShape.List, "[]") with { Member = "Steps2", FormerNames = ["OldSteps"], Item = Field("", FieldShape.Whole, null) });
        InStep(scene, edit => steps.Items()[1].Set(edit, both[0], "9"));
        Check.True(scene.File.Find(both[0])!.Json("Lamp/old_steps") is null && steps.ValueOn(both[0])!.Replace(" ", "") == "[1,9]");
        InStep(scene, steps.PutBack);

        InStep(scene, edit => edit.Set(both[0], "Lamp/oldGroup", """{ "size": 5 }"""));
        var group = new FieldRow(scene, both, "Lamp", Field("group", FieldShape.Group, "{}", null, Field("size", FieldShape.Number, "1"), Field("wide", FieldShape.Number, "2")) with { FormerNames = ["oldGroup"] });
        InStep(scene, edit => group.Inner()[1].Set(edit, both[0], "7"));
        Check.True(scene.File.Find(both[0])!.Json("Lamp/oldGroup") is null && group.Inner()[0].ValueOn(both[0]) == "5" && group.Inner()[1].ValueOn(both[0]) == "7");
    }

    /// <summary>A new item of an empty list is one the engine can read, whatever the list is of.</summary>
    private static void BeginsItems(Scene_ scene, Guid[] both)
    {
        InStep(scene, edit => edit.Set(both[0], "scripts", """[{ "type": "Lamp" }]"""));
        foreach (var (shape, of, given, first) in ((FieldShape, string?, string?, string)[])
            [
                (FieldShape.Vector, "System.Numerics.Vector2", null, "[0,0]"), (FieldShape.Vector, "System.Numerics.Vector3", null, "[0,0,0]"), (FieldShape.Turn, null, null, "[0,0,0,1]"),
                (FieldShape.Colour, null, null, """{"R":1,"G":1,"B":1,"A":1}"""), (FieldShape.Vector, "Game.Spot", """{"x":0,"y":0}""", """{"x":0,"y":0}"""), (FieldShape.Switch, null, null, "false"),
            ])
        {
            var list = new FieldRow(scene, [both[0]], "scripts/0", Field("Some", FieldShape.List, "[]") with { Item = Field("", shape, given) with { Of = of } });
            InStep(scene, edit => list.AddItem(edit));
            Check.Same(list.ValueOn(both[0])!.Replace(" ", ""), $"[{first}]", shape.ToString());
            InStep(scene, list.PutBack);
        }
    }

    /// <summary>Where the document says nothing, what it is based on counts before the code.</summary>
    private static void ReadsBelow()
    {
        var settings = new Settings_();
        Guid[] one = [new(One)];
        FieldRow Now() => new(settings, one, "", Field("quality", FieldShape.Number, "1"));
        Check.True(Now() is { Value: { Json: "5", IsWritten: false }, Origin: FieldOrigin.Below, Scene: null } && Now().StandardOn(one[0]) == "5");
        Now().Set("7", "better");
        Check.True(Now() is { Value: { Json: "7", IsWritten: true }, Origin: FieldOrigin.Own } && Now().StandardOn(one[0]) == "5");
        using (var edit = settings.Edit("back")) Now().PutBack(edit);
        Check.Same(Now().Value.Json, "5");
        Check.True(new FieldRow(settings, one, "", Field("other", FieldShape.Number, "1")) is { Value.Json: "1", Origin: FieldOrigin.Code });
    }

    private static void WritesLetters()
    {
        Check.Same(SceneJson.Text("Tűzfal \"é\" 🎄"), "\"Tűzfal \\\"é\\\" 🎄\"");
        Check.Same(SceneJson.Text("a\\uD83C🎄"), "\"a\\\\uD83C🎄\"");
        Check.Same(SceneJson.Of(SceneJson.Read("""{ "a": "ő", } // more""")), """{"a":"ő"}""");
        Check.True(SceneJson.Read("{") is null && SceneJson.Read(null) is null);
    }

    private static void ListsParts()
    {
        ISceneDocument scene = new Scene_(Text);
        using (var edit = scene.Edit("add"))
        {
            edit.Set(new(One), "scripts", """[{ "type": "Game.Door" }, {}]""");
            edit.Commit();
        }
        Check.Same(string.Join(' ', scene.PartsOf(new(One)).Select(part => $"{part.Path}={part.Name}")), "Transform2D=Transform2D Lamp=Lamp scripts/0=Game.Door scripts/1=?");
        Check.True(scene.Unsaved is [{ Path: "test" }] && scene.PartsOf(Guid.NewGuid()).Count == 0);
    }

    /// <summary>An asset and what a file says of it are two rows of one value, written as an object only where it says something.</summary>
    private static void SaysMoreOfAssets()
    {
        var settings = new Settings_();
        var picture = Field("picture", FieldShape.Asset, "null", null, Field("channel", FieldShape.Choice, "\"red\"")) with { Of = "Game.Picture" };
        FieldRow Now() => new(settings, [Guid.Empty], "", picture);
        void Give(FieldRow row, string json) => row.Set(json, "step");
        Give(Now().AssetAlone, "\"uid://a\"");
        Check.Same(Now().Value.Json, "\"uid://a\"");
        Check.Same(Now().SaidWithAsset!.Value.Json, "\"red\"");
        Give(Now().SaidWithAsset!, "\"green\"");
        Check.Same(Now().Value.Json, """{ "picture": "uid://a", "channel": "green" }""");
        Give(Now().AssetAlone, "\"uid://b\"");
        Check.Same(Now().Value.Json, """{ "picture": "uid://b", "channel": "green" }""", "it keeps what is said");
        Check.True(Now().AssetAlone.Value is { Json: "\"uid://b\"", IsWritten: true });
        Give(Now().SaidWithAsset!, "\"red\"");
        Check.Same(Now().Value.Json, "\"uid://b\"", "the usual is not said");
        Give(Now().SaidWithAsset!, "\"green\"");
        Give(Now().AssetAlone, "null");
        Check.Same(Now().Value.Json, "null", "nothing is said of nothing");
        var plain = new FieldRow(settings, [Guid.Empty], "", Field("other", FieldShape.Asset, "null"));
        Check.True(plain.AssetAlone == plain && plain.SaidWithAsset is null);
    }

    /// <summary>A field that means nothing as the others are is told apart.</summary>
    private static void TellsWhatIsUsed()
    {
        var settings = new Settings_();
        var way = Field("way", FieldShape.Choice, "\"alpha_clip\"") with { Member = "Way" };
        var edge = Field("edge", FieldShape.Number, "1", new() { ["usedWhen.field"] = "Way", ["usedWhen.values"] = "AlphaClip,Other" });
        bool IsUsed() => new FieldRow(settings, [Guid.Empty], "", edge).IsUsed([new(settings, [Guid.Empty], "", way)]);
        Check.True(IsUsed());
        settings.Set(Guid.Empty, "way", "\"blend\"");
        Check.True(!IsUsed());

        // What the code hides is nowhere, what it works out is seen of a running game only, and neither that nor what is only to be read takes a value.
        FieldRow Row(string hint, string says) => new(settings, [Guid.Empty], "", Field("count", FieldShape.Whole, "1", new() { [hint] = says }));
        foreach (var isLive in (bool[])[false, true])
        {
            settings.IsLive = isLive;
            Check.True(!Row("browsable", "false").IsUsed([]) && Row("browsable", "true").IsUsed([]));
            Check.True(Row("result", "true") is { IsReadOnly: true } result && result.IsUsed([]) == isLive && !result.Takes(2));
            Check.True(Row("readOnly", "true") is { IsReadOnly: true } read && read.IsUsed([]) && !read.Takes(2));
            Check.True(Row("readOnly", "false") is { IsReadOnly: false } free && free.IsUsed([]) && free.Takes(2));
        }
    }

    /// <summary>Settings of a file that are no scene.</summary>
    internal sealed class Settings_ : IFieldOwner, IFieldEdit
    {
        public bool IsLive { get; set; }
        private readonly Dictionary<string, string> _own = [];
        public string Path => "";
        public string? Json(Guid key, string path) => _own.GetValueOrDefault(path);
        public string? Below(Guid key, string path) => path == "quality" ? "5" : null;
        public IFieldEdit Edit(string name) => this;
        public void Set(Guid key, string path, string json) => _own[path] = json;
        public void Remove(Guid key, string path) => _own.Remove(path);
        public void Commit() { }
        public void Cancel() { }
        public void Dispose() { }
    }

    /// <summary>A key is one step of a path whatever stands in it: people give names to the values of their scripts.</summary>
    private static void TakesAnyKey()
    {
        const string Thing = "44444444-4444-4444-8444-444444444444";
        var scene = new Scene_($$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "{{Thing}}", "Lamp": { "On/off": true, "On": { "off": 1 } } } ] }""");
        FieldRow Row(string key, FieldShape shape = FieldShape.Switch, string standard = "false") => new(scene, [new(Thing)], "Lamp", Field(key, shape, standard));
        var row = Row("On/off");
        Check.Same((row.Value, row.Path), (new("true", false, true), "Lamp/On~1off"));
        row.Set("false", "off");
        Row("a~b", FieldShape.Number, "0").Set("2", "a number");
        Check.Same(scene.File.Find(new(Thing))!.Json("Lamp"), """{ "On/off": false, "On": { "off": 1 }, "a~b": 2 }""");
        using (var edit = scene.Edit("put back"))
        {
            Row("On/off").PutBack(edit);
            edit.Commit();
        }
        Check.True(!Row("On/off").Value.IsWritten && Row("a~b", FieldShape.Number, "0").Value.Json == "2");
    }

    private static void PicksTopmost()
    {
        var scene = new Scene_(Text);
        scene.Selection.Set(new Guid(Two), new Guid(One));
        Check.Same(scene.Topmost().Single(), new Guid(One));
        scene.Selection.Toggle(new(One));
        Check.Same(scene.Topmost().Single(), new Guid(Two));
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
