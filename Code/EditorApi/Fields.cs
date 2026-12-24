// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>On a <see cref="FieldView"/>: draws the fields of a shape, or only those with a hint or of a type. The one that asks
/// for most wins.</summary>
public sealed class FieldViewAttribute(string id) : RowAttribute(id)
{
    public FieldShape Shape { get; set; }
    /// <summary>The name of a hint the field must have, as <c>range</c>.</summary>
    public string? Hint { get; set; }
    /// <summary>The full name of the type the field must be of.</summary>
    public string? Of { get; set; }
}

/// <summary>Draws the value of a field in the inspector and wherever else fields are shown.</summary>
public abstract class FieldView
{
    /// <summary>Draws the value, and gives the row another when a person did.</summary>
    /// <param name="id">The row's name in its panel.</param>
    public abstract void Draw(PanelUi ui, string id, FieldRow row);

    /// <summary>It takes a whole line under the name, as a list does.</summary>
    public virtual bool IsTall => false;
}

/// <summary>On a <see cref="PartView"/>: draws a whole component or script in place of its plain rows.</summary>
public sealed class PartViewAttribute(string id, string part) : RowAttribute(id)
{
    public string Part { get; } = part;
}

public abstract class PartView
{
    /// <param name="drawRow">Draws one as it would have been drawn, so that a field that is new in the code is never missing.</param>
    public abstract void Draw(PanelUi ui, IReadOnlyList<FieldRow> rows, Action<FieldRow> drawRow);
}

/// <summary>What a field is on all picked entities.</summary>
/// <param name="Json">Its value on the first of them, as a scene has it; <c>null</c> where neither the scene nor the code says one.</param>
/// <param name="IsMixed">It is another on some of them.</param>
/// <param name="IsWritten">A scene holds it for one of them: it is not left to the code's own value.</param>
public readonly record struct FieldValue(string? Json, bool IsMixed, bool IsWritten);

/// <summary>A field of one part of the picked entities, to be shown and changed: the one kind of row for components and
/// scripts. What is written is JSON, as in a scene.</summary>
/// <remarks>Its <see cref="Value"/> is worked out when it is made: make the rows again after <see cref="ISceneDocument.SceneChanged"/>.</remarks>
public sealed class FieldRow
{
    /// <summary>Between the names of a vector that a scene has under a name for each number, <c>x, y</c>.</summary>
    private const string BetweenKeys = ", ";
    private const double HalfTurn = 180;

    private readonly string[] _keys;

    /// <param name="holder">The path of what the field is in: <c>SpotLight3D</c>, or <c>scripts/0/Patrol</c>.</param>
    public FieldRow(ISceneDocument scene, IReadOnlyList<Guid> entities, string holder, FieldDescription field)
    {
        (Scene, Entities, Holder, Field) = (scene, entities, holder, field);
        _keys = field.Key.Split(BetweenKeys);
        Value = Read();
    }

    public ISceneDocument Scene { get; }
    public IReadOnlyList<Guid> Entities { get; }
    public string Holder { get; }
    public FieldDescription Field { get; }
    public FieldValue Value { get; }

    /// <summary>The name for people, made of the one in code: <c>MaxSpeed</c> is "Max speed".</summary>
    public string Title => Field.Hints.GetValueOrDefault("displayName") ?? TitleOf(Field.Member.Length > 0 ? Field.Member : Field.Key);
    public string? Tip => Field.Doc;
    public string? Unit => Field.Hints.GetValueOrDefault("unit");
    public double? Least => Number("range.minimum");
    public double? Most => Number("range.maximum");
    public double? Step => Number("range.step") is > 0 and var step ? step : null;
    public bool Has(string hint) => Field.Hints.Keys.Any(name => name == hint || name.StartsWith(hint + ".", StringComparison.Ordinal));

    /// <summary>What a shown number is times the kept one: an angle is kept in radians and shown in degrees.</summary>
    public double Shown => Unit == "°" ? HalfTurn / Math.PI : 1;

    /// <summary>The rows of a group's own fields.</summary>
    public IReadOnlyList<FieldRow> Inner() => [.. Field.Fields.Select(field => new FieldRow(Scene, Entities, PathOf(Field.Key), field))];

    /// <summary>The value on one of the entities, or what the code gives it where the scene says nothing.</summary>
    public string? ValueOn(Guid entity) => WrittenOn(entity) is { } written ? _keys.Length > 1 ? Filled(written) : written : Field.Default;

    /// <summary>Gives all the entities a value, in an edit that is open, as while a number is dragged.</summary>
    /// <param name="json">An object of its keys for a vector that has several.</param>
    public void Set(ISceneEdit edit, string json)
    {
        foreach (var entity in Entities) Set(edit, entity, json);
    }

    public void Set(ISceneEdit edit, Guid entity, string json)
    {
        if (_keys.Length == 1)
        {
            edit.Set(entity, PathOf(Field.Key), json);
            return;
        }
        // Only the numbers that are others are written.
        var (before, now) = (Members(ValueOn(entity)), Members(json));
        foreach (var key in _keys)
            if (now?[key] is { } value && !JsonNode.DeepEquals(before?[key], value)) edit.Set(entity, PathOf(key), value.ToJsonString());
    }

    /// <summary>Gives all the entities a value, as a step of its own.</summary>
    public void Set(string json, string stepName)
    {
        using var edit = Scene.Edit(stepName);
        Set(edit, json);
        edit.Commit();
    }

    /// <summary>Moves a number on each entity by the same, so that they keep what they differ by.</summary>
    /// <param name="from">What each had when the drag began, from <see cref="ValueOn"/>.</param>
    public void MoveBy(ISceneEdit edit, IReadOnlyList<string?> from, double by)
    {
        for (var index = 0; index < Entities.Count; index++)
        {
            if (from[index] is not { } text || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) continue;
            var moved = Math.Clamp(number + by, Least ?? double.NegativeInfinity, Most ?? double.PositiveInfinity);
            edit.Set(Entities[index], PathOf(Field.Key), Field.Shape == FieldShape.Whole ? ((long)Math.Round(moved)).ToString(CultureInfo.InvariantCulture) : Json(moved));
        }
    }

    /// <summary>Leaves the field to the code again.</summary>
    public void PutBack(ISceneEdit edit)
    {
        foreach (var entity in Entities)
            foreach (var key in _keys) edit.Remove(entity, PathOf(key));
    }

    /// <summary>A number as a scene has it: no longer than a <see langword="float"/> needs.</summary>
    public static string Json(double number) => ((float)number).ToString("R", CultureInfo.InvariantCulture);

    /// <summary><c>MaxSpeed</c>, <c>max_speed</c> and <c>_maxSpeed</c> are "Max speed".</summary>
    public static string TitleOf(string name)
    {
        var title = new System.Text.StringBuilder();
        name = name.Trim('_');
        for (var index = 0; index < name.Length; index++)
        {
            var letter = name[index];
            if (letter == '_') title.Append(' ');
            else if (index == 0) title.Append(char.ToUpperInvariant(letter));
            else if (char.IsUpper(letter) && !char.IsUpper(name[index - 1])) title.Append(' ').Append(index + 1 < name.Length && char.IsUpper(name[index + 1]) ? letter : char.ToLowerInvariant(letter));
            else title.Append(letter);
        }
        return title.ToString();
    }

    private double? Number(string hint) => double.TryParse(Field.Hints.GetValueOrDefault(hint), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    private string PathOf(string key) => Holder.Length == 0 ? key : Holder + "/" + key;

    private FieldValue Read()
    {
        if (Entities.Count == 0) return default;
        var first = ValueOn(Entities[0]);
        var isMixed = false;
        for (var index = 1; index < Entities.Count && !isMixed; index++) isMixed = !Same(first, ValueOn(Entities[index]));
        return new(first, isMixed, Entities.Any(entity => WrittenOn(entity) is not null));
    }

    /// <summary>What the scene's text has: for several keys an object of those that are there.</summary>
    private string? WrittenOn(Guid entity)
    {
        if (Scene.File.Find(entity) is not { } text) return null;
        if (_keys.Length == 1) return text.Json(PathOf(Field.Key));
        var there = new JsonObject();
        foreach (var key in _keys)
            if (text.Json(PathOf(key)) is { } value) there[key] = Parsed(value);
        return there.Count == 0 ? null : there.ToJsonString();
    }

    /// <summary>A vector of which the scene has only some numbers, with the code's own for the rest.</summary>
    private string Filled(string written)
    {
        var (all, given) = (Members(Field.Default) ?? [], Members(written)!);
        foreach (var (key, value) in given) all[key] = value?.DeepClone();
        return all.ToJsonString();
    }

    private static bool Same(string? one, string? other) => one == other || one is not null && other is not null && JsonNode.DeepEquals(Parsed(one), Parsed(other));

    private static JsonObject? Members(string? json) => json is null ? null : Parsed(json) as JsonObject;

    private static JsonNode? Parsed(string json) => JsonNode.Parse(json, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
}

/// <summary>Finds what draws a field.</summary>
public sealed class FieldViews(IEditorContext editor)
{
    private readonly Dictionary<string, FieldView?> _made = [];

    /// <summary>The view for a field: one for its type or hint before one for its shape; null where no plugin brings one, and
    /// its text is shown.</summary>
    public FieldView? Of(FieldDescription field)
    {
        PluginRow? best = null;
        var most = 0;
        foreach (var row in editor.Rows<FieldViewAttribute>())
        {
            var asks = AsksFor(row, field);
            if (asks > most) (best, most) = (row, asks);
        }
        if (best is null) return null;
        if (!_made.TryGetValue(best.Card.Id, out var view)) _made[best.Card.Id] = view = editor.Make<FieldView>(best);
        return view;
    }

    /// <summary>Forgets those made, after a plugin came or went.</summary>
    public void Refresh() => _made.Clear();

    /// <summary>How much a view asks for that the field has; 0 where the field has not all of it.</summary>
    private static int AsksFor(PluginRow row, FieldDescription field)
    {
        const int ForShape = 1, ForHint = 2, ForType = 4;
        var asks = 0;
        var values = row.Card.Values;
        if (values.TryGetValue("shape", out var shape))
        {
            if (!shape.Equals(field.Shape.ToString(), StringComparison.OrdinalIgnoreCase)) return 0;
            asks += ForShape;
        }
        if (values.TryGetValue("hint", out var hint))
        {
            if (!field.Hints.Keys.Any(name => name == hint || name.StartsWith(hint + ".", StringComparison.Ordinal))) return 0;
            asks += ForHint;
        }
        if (values.TryGetValue("of", out var type))
        {
            if (type != field.Of) return 0;
            asks += ForType;
        }
        return asks;
    }
}
