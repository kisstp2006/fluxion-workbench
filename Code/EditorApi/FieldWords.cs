// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.Scripting;
using Fluxion.SceneText;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>Says what a field is called and what a value of it is, where they are told of without its row: "Strength", "1850 lm".</summary>
/// <param name="nameOf">What a thing is called that a value names; null where nobody knows.</param>
/// <param name="layers">What the project calls its layers.</param>
public sealed class FieldWords(PartLooks looks, ICode? code = null, IAssets? assets = null, Func<Guid, string?>? nameOf = null, LayerWords? layers = null)
{
    private const string Nothing = "–";

    /// <summary>What a path of a thing leads to: the name of the part, and the field; null for the part itself, and where the code does not have it.</summary>
    /// <param name="path">With the scripts by their types (<see cref="PartOf.ByType"/>).</param>
    /// <param name="script">What a script there goes by, where that is another thing than its type (<see cref="ICode.NameOf"/>).</param>
    public (string Part, FieldDescription? Field) At(string path, string? script = null)
    {
        if (PartOf.ScriptIn(path) is { } at) return (script ?? at.Type, at.Field.Length == 0 ? null : code?.Find(script ?? at.Type)?.FieldAt(ScenePath.Steps(at.Field)));
        var steps = ScenePath.Steps(path);
        return (steps[0], steps.Length == 1 ? null : code?.Find(steps[0])?.FieldAt(steps.AsSpan(1)));
    }

    /// <summary>What the last step of a path is called: a field, or the part itself.</summary>
    public string TitleOf(string path, string? script = null) => At(path, script) is (var part, { Key.Length: > 0 } field) ? looks.TitleOf(part, field) : looks.TitleAt(path, script) is var whole && whole.LastIndexOf(": ", StringComparison.Ordinal) is > 0 and var end ? whole[(end + 2)..] : whole;

    /// <summary>A value in words.</summary>
    /// <param name="ui">For what is called by the program's own words, as a colour.</param>
    /// <param name="unit">Whether the unit stands behind a number.</param>
    public string Of(PanelUi ui, string path, string? json, bool unit = true, string? script = null) => At(path, script) is var (part, field) ? Of(ui, part, field, json, unit, nameOf) : Nothing;

    /// <summary>The value of a field that is only to be read; nothing where it is another on some of its things.</summary>
    public string Of(PanelUi ui, FieldRow row) => row.Value.IsMixed ? Nothing
        : Of(ui, row.Holder.Split('/')[0], row.Field, row.Value.Json, true, thing => (row.Owner as IRunningFields)?.NameOf(thing) ?? row.Scene?.NameOf(thing) ?? nameOf?.Invoke(thing));

    private string Of(PanelUi ui, string part, FieldDescription? field, string? json, bool unit, Func<Guid, string?>? nameOf)
    {
        // Where nobody says it, that of the code counts.
        var value = SceneJson.Read(json ?? field?.Default);
        if (value is null) return Nothing;
        if (value is JsonValue one && one.GetValueKind() is JsonValueKind.True or JsonValueKind.False) return ui.WordOf(value.GetValue<bool>());
        var behind = unit && field is not null && FieldRow.UnitOf(field) is { } its ? (its.StartsWith('°') ? "" : "\u00A0") + its : "";
        var shown = field is null ? 1 : FieldRow.ShownOf(field);
        return (field?.Shape, value) switch
        {
            (FieldShape.Choice, JsonValue) when field!.Choices.FirstOrDefault(choice => choice.Name == value.ToString()) is { } chosen => looks.TitleOf(part, chosen),
            (FieldShape.Asset, JsonValue) => NameOfAsset(value.ToString()),
            (FieldShape.Entity, JsonValue) => Guid.TryParse(value.ToString(), out var thing) ? nameOf?.Invoke(thing) ?? thing.ToString() : Nothing,
            (FieldShape.Turn, _) => string.Join(", ", DegreesOf(value).Select(Rounded)) + (unit ? "°" : ""),
            (FieldShape.Whole, JsonValue) when layers is not null && IsNumber(value) && LayerWords.KindOf(field) is { } kind => layers.Of(part, kind, unchecked((uint)(long)value.GetValue<double>())),
            (_, JsonObject members) when ColourIn(members) is { } colour => ui.WordsOf(colour, field?.Hints.Keys.Any(static hint => hint.StartsWith("kelvin", StringComparison.Ordinal)) == true),
            (_, JsonArray items) when items.Count > 0 && items.All(IsNumber) => string.Join(", ", items.Select(item => Rounded(item!.GetValue<double>() * shown))) + behind,
            (_, JsonObject members) when members.Count > 0 && members.All(static member => IsNumber(member.Value)) => string.Join(", ", members.Select(member => Rounded(member.Value!.GetValue<double>() * shown))) + behind,
            (_, JsonArray items) => $"({items.Count})",
            (_, JsonValue) when IsNumber(value) => Rounded(value.GetValue<double>() * shown) + behind,
            (_, JsonValue) => $"“{value}”",
            _ => SceneJson.Of(value),
        };
    }

    /// <summary>Both values of a change, the unit once where it is that of both: "1200 → 1850 lm".</summary>
    public string Of(PanelUi ui, string path, string? was, string? now, string? script = null) => $"{Of(ui, path, was, !IsNumber(SceneJson.Read(was)) || !IsNumber(SceneJson.Read(now)), script)} → {Of(ui, path, now, script: script)}";

    private static bool IsNumber(JsonNode? value) => value is JsonValue one && one.GetValueKind() == JsonValueKind.Number;
    private static string Rounded(double number) => (Math.Round(number, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture);

    private string NameOfAsset(string id) => assets?.Database is { } database && database.TryParse(id, out var asset) && database.FileSystemPathOf(asset) is { } path ? Path.GetFileNameWithoutExtension(path) : id;

    private static double[] DegreesOf(JsonNode value)
    {
        var parts = value is JsonArray items ? items.ToArray() : [.. value.AsObject().Select(static member => member.Value)];
        if (parts.Length != 4 || !parts.All(IsNumber)) return [];
        var numbers = parts.Select(static part => (float)part!.GetValue<double>()).ToArray();
        var degrees = new Transform3D { Rotation = Quaternion.Normalize(new(numbers[0], numbers[1], numbers[2], numbers[3])) }.RotationDegrees;
        return [degrees.X, degrees.Y, degrees.Z];
    }

    private static Color? ColourIn(JsonObject members)
    {
        if (members.Count is not (3 or 4) || !members.All(static member => member.Key is "r" or "g" or "b" or "a" or "R" or "G" or "B" or "A" && IsNumber(member.Value))) return null;
        float Part(string small, float otherwise) => (members[small] ?? members[small.ToUpperInvariant()])?.GetValue<double>() is { } number ? (float)number : otherwise;
        return new(Part("r", 0), Part("g", 0), Part("b", 0), Part("a", 1));
    }
}

public static class FieldsOfParts
{
    /// <summary>The field that steps lead to from a component or script, one of a field's own fields too; null where the code does not have it.</summary>
    /// <param name="steps">The keys as a scene has them, also those that a field had before, and the places in lists.</param>
    public static FieldDescription? FieldAt(this PartDescription part, ReadOnlySpan<string> steps)
    {
        IReadOnlyList<FieldDescription> fields = part.Fields;
        FieldDescription? at = null;
        foreach (var step in steps)
        {
            at = at is { Shape: FieldShape.List } ? at.Item : fields.FirstOrDefault(field => field.Key == step || field.FormerNames.Contains(step));
            if (at is null) return null;
            fields = at.Fields;
        }
        return at;
    }
}
