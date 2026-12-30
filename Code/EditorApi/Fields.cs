// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;
using Fluxion.SceneText;
using Fluxion.Workbench;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>On a <see cref="FieldView"/>: draws the fields of a shape, or only those with a hint or of a type. The one that asks
/// for most wins. Of two that ask for the same it is the one with the lesser <see cref="RowAttribute.Order"/>, and one that says none of a plugin that came from elsewhere
/// stands behind all of the program: to have a shape in place of the program, say <see cref="ReplacesAttribute"/> with the id of its view, or an order below 0.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class FieldViewAttribute(string id) : RowAttribute(id)
{
    public FieldShape Shape { get; set; }
    /// <summary>The name of a hint the field must have, as <c>range</c>.</summary>
    public string? Hint { get; set; }
    /// <summary>The full name of the type the field must be of.</summary>
    public string? Of { get; set; }
    /// <summary>The fields themselves, each by its component and its key, <c>AnimatedSprite2D/animation</c>, with a space between several: for one whose value
    /// means more than its type says, as a number that stands for a name.</summary>
    public string? Field { get; set; }
}

/// <summary>Draws the value of a field in the inspector and wherever else fields are shown.</summary>
public abstract class FieldView
{
    /// <summary>Draws the value, and gives the row another when a person did.</summary>
    /// <param name="id">The row's name in its panel.</param>
    public abstract void Draw(PanelUi ui, string id, FieldRow row);

    /// <summary>It takes a whole line under the name, as a list does.</summary>
    public virtual bool IsTall => false;

    /// <summary>It can be drawn as small as an icon at the end of the line of another field, as the picture that a number is multiplied with
    /// (<see cref="Core.Assets.MultipliesAttribute"/>). Else such a field has a line of its own.</summary>
    public virtual bool CanBeSmall => false;
    public virtual void DrawSmall(PanelUi ui, string id, FieldRow row) => Draw(ui, id, row);

    /// <summary>The value in words, where it is only shown, as while an animation moves it: the name that a number stands for. Null where the value
    /// tells enough by itself.</summary>
    public virtual string? WordsOf(FieldRow row) => null;
}

/// <summary>On an <see cref="IStandIn"/>: the field that it tells of, by its component and the keys of the row.</summary>
/// <param name="field">With a comma and a space between those that stand in one row: <c>width, height</c>.</param>
public sealed class StandInAttribute(string part, string field) : RowAttribute("")
{
    public string Part { get; } = part;
    public string Field { get; } = field;
}

/// <summary>Tells what counts while a field says nothing of its own, as the size of its picture for a sprite whose size is nought.</summary>
public interface IStandIn
{
    /// <returns>A few quiet words under the field; null where the field's own value counts.</returns>
    string? Of(FieldRow row);
}

/// <summary>What has the fields that rows show and change: a scene, the settings files are imported by, materials. What a field is of goes by
/// a UUID: a thing of the scene, an asset.</summary>
public interface IFieldOwner
{
    /// <summary>What tells it from others: the file of a document.</summary>
    string Path { get; }

    /// <summary>The scene its fields are of, in which things are pointed at and dropped from; null for what is of no scene.</summary>
    ISceneDocument? Scene => this as ISceneDocument;

    /// <summary>Whether its values are those of a game that runs, which stand in no file.</summary>
    bool IsLive => false;

    /// <summary>What it says itself at a path such as <c>SpotLight3D/intensity</c>; null where it says nothing.</summary>
    string? Json(Guid key, string path);

    /// <summary>What counts where it says nothing and before the code's own value: that of the file an instance is made from, or of the
    /// settings that these are based on. Null where there is none.</summary>
    string? Below(Guid key, string path) => null;

    /// <summary>What is seen in place of what it says, as at a time of an animation; null where that is what is seen. Rows show it, and what is changed in them begins with it.</summary>
    /// <param name="path">Of a field; or of a whole part, for an object of those of its fields that are seen otherwise.</param>
    string? Shown(Guid key, string path) => null;

    /// <summary>What a person is told who would change a field that has its value from something else for now; null where it can be changed.</summary>
    string? WhyItStays(Guid key, string path) => null;

    /// <summary>Begins a change, one step to undo however much is done in it.</summary>
    IFieldEdit Edit(string name);

    /// <summary>What else can be done with a field, for its menu: beside putting it back, copying and pasting it.</summary>
    IReadOnlyList<Workbench.Interface.MenuItem> MenuOf(FieldRow row) => [];

    /// <summary>What stands at the end of a field's line to have its value kept, as one of the running game is in its scene; null where there is nothing to keep. It is asked
    /// in every frame.</summary>
    FieldPin? PinOf(FieldRow row) => null;
}

/// <summary>The pin at the end of a field's line.</summary>
/// <param name="IsOn">The value is kept.</param>
/// <param name="Tip">What it does, or why it does nothing.</param>
/// <param name="Press">Keeps the value, or keeps it no more; null where that cannot be done.</param>
public readonly record struct FieldPin(bool IsOn, string Tip, Action? Press);

/// <summary>An open change of fields, seen at once. Let go of without a commit it leaves nothing.</summary>
public interface IFieldEdit : IDisposable
{
    /// <summary>Gives a value at a path such as <c>SpotLight3D/intensity</c> or <c>scripts/0/Health</c>.</summary>
    /// <param name="json">The value as a scene has it.</param>
    void Set(Guid key, string path, string json);
    /// <summary>Takes away what is written at a path, a component, a script or a field: that of below counts again then, or the
    /// code's own.</summary>
    void Remove(Guid key, string path);
    void Commit();
    void Cancel();
}

/// <summary>Changes fields as a person does: all that is done until the button is up again is one step to undo. Service.
/// <code>if (ui.Tick(id, ref on)) edits.Change(ui, row, (edit, _) => row.Set(edit, on ? "true" : "false"));</code></summary>
public interface IFieldEdits
{
    /// <param name="change">Is given the open edit, and what the field was on each entity when the button went down, for
    /// <see cref="FieldRow.MoveBy"/>.</param>
    void Change(PanelUi ui, FieldRow row, Action<IFieldEdit, IReadOnlyList<string?>> change);

    /// <summary>Has the next thing that is clicked on, in the tree or in a view, given to a field of a scene (<see cref="IPointing"/>); asked
    /// again for the same field it asks no more.</summary>
    /// <param name="fits">Which things the field takes; all where it is left out.</param>
    void Point(FieldRow row, Action<Guid> pointed, Func<Guid, bool>? fits = null);
    /// <summary>Whether a thing is to be pointed at for this field.</summary>
    bool IsPointing(FieldRow row);

    /// <summary>What a field is called where it is shown: also what a step or a question about it calls it.</summary>
    string TitleOf(FieldRow row) => row.Title;

    /// <summary>The field that a person types in or drags now, for what shows something of it elsewhere, as a view a lamp's reach; null for none.</summary>
    FieldRow? InHand => null;
    event Action? InHandChanged { add { } remove { } }

    /// <summary>To be told of each field that is drawn, whether it is typed in or dragged (<see cref="PanelUi.IsWorkedIn"/>).</summary>
    void Hold(FieldRow row, bool isInHand) { }

    /// <summary>To be asked at the end of each frame of a panel that draws fields: a drag that ended is then a step, and whatever else
    /// is changed next is another.</summary>
    void EndIfDone(PanelUi ui) { }
}

/// <summary>Draws fields as lines, the same wherever fields are shown: the name, a dot where the value is not the usual one, the value, and a menu that puts
/// it back, copies and pastes it. Service.</summary>
public interface IFieldLines
{
    void Draw(PanelUi ui, FieldRow row, FieldLine line = default);

    /// <summary>The rows as they stand under each other: those that the code puts together by <c>[Category]</c> are one group, after those that are in none,
    /// and a picture stands in the line of what it is multiplied with. For whoever draws the groups another way than <see cref="DrawAll"/>.</summary>
    IReadOnlyList<FieldGroup> GroupsOf(IReadOnlyList<FieldRow> rows);

    /// <summary>Draws rows one under the other, each group under its name, which folds it.</summary>
    void DrawAll(PanelUi ui, IReadOnlyList<FieldRow> rows, int depth = 0)
    {
        foreach (var group in GroupsOf(rows)) DrawGroup(ui, group, depth);
    }

    void DrawGroup(PanelUi ui, FieldGroup group, int depth = 0);

    /// <summary>Gives a line that was drawn otherwise, by <see cref="PanelUi.Field"/>, what each has: to be called right behind it.</summary>
    /// <param name="line">What the line was called in its panel.</param>
    /// <param name="title">What the field is called in the names of steps; by its own title where it is left out.</param>
    void Offer(PanelUi ui, FieldRow row, string line, string? title = null);
}

/// <summary>Fields that stand together.</summary>
/// <param name="Key">What the code calls it; empty for those that are in no group.</param>
/// <param name="Title">The same in the person's language.</param>
/// <param name="Lines">Each row, and the one that stands small at the end of its line.</param>
public sealed record FieldGroup(string Key, string Title, IReadOnlyList<(FieldRow Row, FieldRow? Beside)> Lines);

/// <summary>What is otherwise in one line of a field.</summary>
/// <param name="Title">What it is called, where its own title does not say it.</param>
/// <param name="Depth">So many groups it is in.</param>
/// <param name="DrawValue">Draws the value in place of the field's own view.</param>
public readonly record struct FieldLine(string? Title = null, int Depth = 0, Action<PanelUi, FieldRow>? DrawValue = null)
{
    /// <summary>The name stands above the value, as a long one does.</summary>
    public bool IsAbove { get; init; }
    /// <summary>A field that stands small at the end of the line (<see cref="FieldView.CanBeSmall"/>).</summary>
    public FieldRow? Beside { get; init; }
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

/// <summary>On an <see cref="IInspectorSection"/>: a stretch of the inspector of its own beside the cards of what is picked, as the groups it is in.
/// With an <see cref="RowAttribute.Order"/> below 0 it stands above the cards, else under them.
/// <code>[InspectorSection("uses", Order = 10)]</code></summary>
public sealed class InspectorSectionAttribute(string id) : RowAttribute(id);

/// <summary>Draws a section of the inspector. It is made once and let go of with its plugin.</summary>
public interface IInspectorSection
{
    /// <summary>Whether there is something to show for what is picked. It is asked in every frame.</summary>
    bool Fits(ISceneDocument scene, IReadOnlyList<Guid> picked) => true;
    void Draw(PanelUi ui, ISceneDocument scene, IReadOnlyList<Guid> picked);
    /// <summary>What the pointer and the keys do in the inspector while the section is seen, for one that draws something of its own.</summary>
    /// <returns>Whether it was for the section, and for nobody else then.</returns>
    bool Handle(in PanelInput input) => false;
}

/// <summary>On an <see cref="IFieldMark"/>: a small button at the end of the lines of fields, as the key of an animation.
/// <code>[FieldMark("key", Order = 1)]</code></summary>
public sealed class FieldMarkAttribute(string id) : RowAttribute(id);

/// <summary>Gives the fields of a scene a small button behind their value. It is made once and let go of with its plugin. The settings of files, what lives in a game,
/// lists, groups and what cannot be changed have none.</summary>
public interface IFieldMark
{
    /// <summary>Null for a field that has none. It is asked for each line in every frame, of all that is picked: keep what was found out.</summary>
    FieldMark? Of(FieldRow row);

    /// <summary>What a right click on it offers, and what stands at the end of the field's own menu.</summary>
    IReadOnlyList<MenuItem> MenuOf(FieldRow row) => [];
}

/// <summary>A small button at the end of a field's line.</summary>
/// <param name="Icon">Its name, as in <see cref="Icons"/>.</param>
/// <param name="Ink">A colour of the theme by its name; null for a quiet one.</param>
/// <param name="IsOn">It stands on a ground, as a key that is right here.</param>
/// <param name="Press">Null for one that only shows something.</param>
public readonly record struct FieldMark(string Icon, string? Ink, bool IsOn, string Tip, Action? Press);

/// <summary>On an <see cref="InspectorPage"/>: what the inspector shows while a panel is worked in that picks something else than things
/// of a scene, as the settings of files.
/// <code>[InspectorPage("files", "fluxion.files.files")]</code></summary>
/// <param name="panel">The whole id of that panel.</param>
public sealed class InspectorPageAttribute(string id, string panel) : RowAttribute(id)
{
    public string Panel { get; } = panel;
}

/// <summary>A page of the inspector in place of the things that are picked. It is made once and let go of with its plugin.</summary>
public abstract class InspectorPage : IDisposable
{
    /// <summary>Whether there is something to show now; else the next page is asked, and then the picked things are shown.</summary>
    public abstract bool Fits();
    public abstract void Draw(PanelUi ui);
    /// <summary>As <see cref="IInspectorSection.Handle"/>.</summary>
    public virtual bool Handle(in PanelInput input) => false;
    /// <summary>What it shows of a file that is picked says more than the small picture of it, which is left out then.</summary>
    public virtual bool IsThePicture => false;
    public virtual void Dispose() { }
}

/// <summary>Where the value of a field is from.</summary>
public enum FieldOrigin
{
    /// <summary>The code's own.</summary>
    Code,
    /// <summary>The file an instance is made from, or the settings that these are based on.</summary>
    Below,
    /// <summary>The document itself has it written.</summary>
    Own,
}

/// <summary>What a field is on all picked entities.</summary>
/// <param name="Json">Its value on the first of them, as a scene has it; <c>null</c> where nobody says one.</param>
/// <param name="IsMixed">It is another on some of them.</param>
/// <param name="IsWritten">The document itself has it for one of them.</param>
public readonly record struct FieldValue(string? Json, bool IsMixed, bool IsWritten);

/// <summary>A field of one part of the picked entities, to be shown and changed: the one kind of row for components, scripts and the
/// settings of files. What is written is JSON, as in a scene. A value under a name the field had before is read too, and stands
/// under the one it has now as soon as it is changed.</summary>
/// <remarks>Its <see cref="Value"/> is worked out when it is made: make the rows again after <see cref="IDocument.Changed"/>,
/// <see cref="ISceneDocument.SceneChanged"/> or <see cref="ISceneDocument.Posed"/>.</remarks>
public sealed class FieldRow
{
    /// <summary>Between the names of a vector that a scene has under a name for each number, <c>x, y</c>.</summary>
    internal const string BetweenKeys = ", ";
    private const double HalfTurn = 180;

    private readonly string[] _keys;
    /// <summary>The keys it had before.</summary>
    private readonly string[] _formerKeys;
    /// <summary>The list or group it is in; null for a field of the part itself.</summary>
    private readonly FieldRow? _within;
    /// <summary>Those of its entities that have to be asked to know what it is on all.</summary>
    private readonly IReadOnlyList<Guid> _unlike;

    /// <param name="holder">The path of what the field is in: <c>SpotLight3D</c>, <c>scripts/0/Patrol</c>, or nothing.</param>
    public FieldRow(IFieldOwner owner, IReadOnlyList<Guid> entities, string holder, FieldDescription field) : this(owner, entities, holder, field, null, entities) { }

    /// <param name="part">What the entities have in the holder, where the rows of a whole part are made of many of them: they are gone over once for all rows.</param>
    public FieldRow(IFieldOwner owner, IReadOnlyList<Guid> entities, string holder, FieldDescription field, PartOnMany part) : this(owner, entities, holder, field, null, part.Unlike, part) { }

    /// <summary>The places a value may be in, made once: each is asked for thousands of things.</summary>
    private readonly Func<Guid, string, string?> _json, _below, _shown;

    private FieldRow(IFieldOwner owner, IReadOnlyList<Guid> entities, string holder, FieldDescription field, FieldRow? within, IReadOnlyList<Guid> unlike, PartOnMany? part = null)
    {
        (Owner, Entities, Holder, Field, _within, _unlike) = (owner, entities, holder, field, within, unlike);
        (_json, _below, _shown) = (owner.Json, owner.Below, owner.Shown);
        _placeOn = part is not null ? part.PlaceOn : within?._placeOn is { } place ? entity => Within(place(entity), within.Field.Key) : null;
        _keys = field.Key.Split(BetweenKeys);
        // A component whose keys are written small had its former ones so too.
        _formerKeys = _keys.Length > 1 ? [] : field.Key == field.Member ? [.. field.FormerNames] : [.. field.FormerNames.Select(SmallKeyOf)];
        Value = part is not null && _keys.Length == 1 && part.HasAny(_formerKeys) == false && part.ValueOf(field.Key, field.Default) is { } known ? known : Read(ValueOf);
        if (part?.IsSeenOtherwise(_keys) == false) _isSeenOtherwise = false;
    }

    public IFieldOwner Owner { get; }
    /// <summary>The scene it is of; null for a field of something else, as of a file's settings.</summary>
    public ISceneDocument? Scene => Owner.Scene;
    public IReadOnlyList<Guid> Entities { get; }
    /// <summary>The path of what it is in, on the first of the entities where that is not the same on all.</summary>
    public string Holder { get; }
    /// <summary>The same on one of them: two may have the same script at other places.</summary>
    public string HolderOn(Guid entity) => _placeOn?.Invoke(entity) ?? Holder;
    /// <summary>Null where <see cref="Holder"/> is so on all.</summary>
    private readonly Func<Guid, string>? _placeOn;
    public FieldDescription Field { get; }
    /// <summary>What is seen: what the document says, or what is seen in the place of that for now (<see cref="IFieldOwner.Shown"/>).</summary>
    public FieldValue Value { get; }

    /// <summary>What the document says, whatever is seen.</summary>
    public FieldValue Said => _said ??= IsSeenOtherwise ? Read(SaidOn) : Value;
    private FieldValue? _said;

    /// <summary>Something else than what the document says is seen on one of the entities.</summary>
    public bool IsSeenOtherwise => _isSeenOtherwise ??= _within?.IsSeenOtherwise == true || _unlike.Any(entity => _keys.Any(key => Owner.Shown(entity, PathOn(entity, key)) is not null));
    private bool? _isSeenOtherwise;

    /// <summary>What a person is told who would change it while something else says what it is; null where it can be changed.</summary>
    public string? WhyItStays => IsSeenOtherwise ? (_whyItStays ??= new(_unlike.SelectMany(entity => _keys.Select(key => Owner.WhyItStays(entity, PathOn(entity, key)))).FirstOrDefault(static why => why is not null) ?? _within?.WhyItStays)).Value : null;
    /// <summary>What was found out: it is asked in each frame, and where nothing stays each of the entities was asked.</summary>
    private System.Runtime.CompilerServices.StrongBox<string?>? _whyItStays;

    /// <summary>The name for people, made of the one in code: <c>MaxSpeed</c> is "Max speed".</summary>
    public string Title => TitleOf(Field);
    public static string TitleOf(FieldDescription field) => field.Hints.GetValueOrDefault(TitleHint) ?? TitleOf(field.Member.Length > 0 ? field.Member : field.Key);
    /// <summary>The hint with the very title of a field, as .NET's <c>[DisplayName]</c> gives it.</summary>
    public const string TitleHint = "displayName";
    /// <summary>What its code says of it; <see cref="Looks.TipOf"/> has it in the language of the editor.</summary>
    public string? Tip => Field.Doc;
    public string? Unit => UnitOf(Field);
    public static string? UnitOf(FieldDescription field) => field.Hints.GetValueOrDefault("unit");
    /// <summary>The words that stand in a number as long as nobody says one, as "none" for a limit; null where the standard value stands there.</summary>
    public string? Unsaid => Value.IsWritten || IsSeenOtherwise ? null : Field.Hints.GetValueOrDefault(UnsaidHint);
    public const string UnsaidHint = "unsaid";
    public double? Least => Number("range.minimum");
    public double? Most => Number("range.maximum");
    public double? Step => Number("range.step") is > 0 and var step ? step : null;
    /// <summary>From where to where it usually is; it may go beyond (<see cref="Core.Scripting.UsualAttribute"/>). Null where nobody says it.</summary>
    public (double Least, double Most)? Usual => Number("usual.minimum") is { } least && Number("usual.maximum") is { } most ? (least, most) : null;
    public bool Has(string hint) => Field.Hints.Keys.Any(name => name == hint || name.StartsWith(hint + ".", StringComparison.Ordinal));

    /// <summary>It is shown and not changed: by .NET's <c>[ReadOnly(true)]</c>, or as what the code works out by itself.</summary>
    public bool IsReadOnly => IsResult || IsReadOnlyByHint(Field);
    /// <summary>What the code works out by itself as the game runs (<see cref="Core.Scripting.ResultAttribute"/>).</summary>
    public bool IsResult => Field.Hints.ContainsKey("result");
    private static bool IsReadOnlyByHint(FieldDescription field) => field.Hints.GetValueOrDefault("readOnly") == "true";
    /// <summary>Whether the code wants a field not to be shown, by .NET's <c>[Browsable(false)]</c>.</summary>
    public static bool IsHidden(FieldDescription field) => field.Hints.GetValueOrDefault("browsable") == "false";

    /// <summary>What a shown number is times the kept one: an angle is kept in radians and shown in degrees, and so is how fast one turns. A cone is
    /// kept from its middle to its edge and shown from edge to edge, as it is seen.</summary>
    public double Shown => ShownOf(Field);
    public static double ShownOf(FieldDescription field) => UnitOf(field) is "°" or "°/s" && !field.Hints.ContainsKey(HeldAsShown) ? HalfTurn / Math.PI * (field.Hints.GetValueOrDefault("handle") == "Cone" ? 2 : 1) : 1;

    /// <summary>The hint that a number is kept in the unit it is shown in, an angle too: as by scripts that count in degrees.</summary>
    public const string HeldAsShown = "heldAsShown";

    /// <summary>What the code puts it under, by .NET's <c>[Category]</c>; empty where it says none.</summary>
    public string Category => Field.Hints.GetValueOrDefault("category") ?? "";

    /// <summary>Whether it means something as the others are now (<see cref="Core.Scripting.UsedWhenAttribute"/>, <see cref="Core.Scripting.UsedBesideAttribute"/>, <see cref="Core.Scripting.UnusedBesideAttribute"/>):
    /// one that does nothing is not shown, and neither is one that the code hides, nor what it works out where no game runs.</summary>
    /// <param name="others">The rows of what it is a field of.</param>
    public bool IsUsed(IReadOnlyList<FieldRow> others)
    {
        if (IsHidden(Field) || IsResult && !Owner.IsLive) return false;
        if (Lacks("usedBeside", isThere: true) || Lacks("unusedBeside", isThere: false)) return false;
        if (!Field.Hints.TryGetValue("usedWhen.field", out var member) || others.FirstOrDefault(other => other.Field.Member == member) is not { Value.IsMixed: false } deciding) return true;
        var value = deciding.Value.Json?.Trim('"').Replace("_", "");
        return Field.Hints["usedWhen.values"].Split(',').Contains(value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether a hint names a part that is to be on the things, or is not to, and one of them has it otherwise.</summary>
    private bool Lacks(string hint, bool isThere) =>
        Field.Hints.TryGetValue(hint, out var part) && (Owner as IThingOwner ?? Scene) is { } things && Entities.Any(entity => things.ValueOf(entity, part) is not null != isThere);

    /// <summary>Those rows that mean something as the others are.</summary>
    public static IReadOnlyList<FieldRow> UsedOf(IReadOnlyList<FieldRow> rows) => rows.All(row => row.IsUsed(rows)) ? rows : [.. rows.Where(row => row.IsUsed(rows))];

    /// <summary>The asset alone, where a file may say one more thing of it, as from which channel of a picture a number is read; else the row itself.</summary>
    public FieldRow AssetAlone => (_split ??= AssetAndMore.Of(this)).Asset;
    /// <summary>That one more thing (<see cref="Core.Assets.SavedWithAttribute"/>); null where there is none.</summary>
    public FieldRow? SaidWithAsset => (_split ??= AssetAndMore.Of(this)).More;
    private (FieldRow Asset, FieldRow? More)? _split;

    /// <summary>The rows of a group's own fields.</summary>
    public IReadOnlyList<FieldRow> Inner() => [.. Field.Fields.Select(field => new FieldRow(Owner, Entities, PathOf(Field.Key), field, this, _unlike))];

    /// <summary>The rows of a list's items, as many as all the entities have.</summary>
    public IReadOnlyList<FieldRow> Items()
    {
        if (Field.Item is not { } item || Entities.Count == 0) return [];
        var count = _unlike.Min(entity => ItemsOn(entity).Count);
        return [.. Enumerable.Range(0, count).Select(index => new FieldRow(Owner, Entities, PathOf(Field.Key), item with { Key = Json(index) }, this, _unlike))];
    }

    /// <summary>Whether the document itself has the value on one of the entities, or the file it is an instance of, or only the code.</summary>
    public FieldOrigin Origin => _origin ??= Value.IsWritten ? FieldOrigin.Own : _unlike.Any(entity => At(entity, _below) is not null) ? FieldOrigin.Below : FieldOrigin.Code;
    private FieldOrigin? _origin;

    /// <summary>The value on one of the entities, as it is seen; where the document says nothing it is <see cref="StandardOn"/>.</summary>
    public string? ValueOn(Guid entity) => ValueOf(entity, WrittenOn(entity));

    private string? ValueOf(Guid entity, string? written) => SeenOn(entity) is not { } seen ? SaidOn(entity, written) : _keys.Length > 1 ? Filled(seen, SaidOn(entity, written)) : seen;

    /// <summary>What is seen in the place of what is said; of several keys an object of those of which something is.</summary>
    private string? SeenOn(Guid entity) => At(entity, _shown) ?? (_within?.SeenOn(entity) is not null ? _within.PartOn(entity, _keys) : null);

    /// <summary>What the document says on one of the entities, whatever is seen.</summary>
    public string? SaidOn(Guid entity) => SaidOn(entity, WrittenOn(entity));

    private string? SaidOn(Guid entity, string? written) => written is null ? StandardOn(entity) : _keys.Length > 1 ? Filled(written, StandardOn(entity)) : written;

    /// <summary>What the value is on one of the entities when it is put back: that of below, or the code's own.</summary>
    public string? StandardOn(Guid entity) => At(entity, _below) is not { } below ? _within?.PartOn(entity, _keys) ?? Field.Default : _keys.Length > 1 ? Filled(below, Field.Default) : below;

    /// <summary>What the numbers of a colour are called here, red first: a script has the names of the code, a component small ones.</summary>
    public IReadOnlyList<string> ColourKeys => (Members(Field.Default) is { } standard ? standard.ContainsKey(CodeColour[0]) : IsNamedAsInCode) ? CodeColour : SmallColour;
    /// <summary>What a script has and what a connection gives goes by the names of the code.</summary>
    private bool IsNamedAsInCode => Holder.StartsWith(PartOf.Scripts + "/", StringComparison.Ordinal) || Holder.StartsWith(LinkedParts.Connections + "/", StringComparison.Ordinal);
    private static readonly string[] CodeColour = ["R", "G", "B", "A"], SmallColour = ["r", "g", "b", "a"];

    /// <summary>Gives all the entities a value, in an edit that is open, as while a number is dragged.</summary>
    /// <param name="json">An object of its keys for a vector that has several.</param>
    public void Set(IFieldEdit edit, string json)
    {
        foreach (var entity in Entities) Set(edit, entity, json);
    }

    public void Set(IFieldEdit edit, Guid entity, string json)
    {
        _within?.MakePlace(edit, entity);
        if (_keys.Length == 1)
        {
            edit.Set(entity, PathOn(entity, Field.Key), json);
            RemoveFormer(edit, entity);
            return;
        }
        // Only the numbers that are others are written.
        var (before, now) = (Members(ValueOn(entity)), Members(json));
        foreach (var key in _keys)
            if (now?[key] is { } value && !JsonNode.DeepEquals(before?[key], value)) edit.Set(entity, PathOn(entity, key), SceneJson.Of(value));
    }

    /// <summary>Gives all the entities a value, as a step of its own.</summary>
    public void Set(string json, string stepName)
    {
        using var edit = Owner.Edit(stepName);
        Set(edit, json);
        edit.Commit();
    }

    /// <summary>One number of the value on an entity: of a vector the one at <paramref name="index"/>, of a plain number
    /// itself. Null where there is none.</summary>
    public double? NumberOn(Guid entity, int index = 0) => NumberIn(ValueOn(entity), index);

    /// <summary>Whether that number is another on some of the entities, though others of the vector may be the same.</summary>
    public bool IsMixedAt(int index)
    {
        if (!Value.IsMixed) return false;
        // Asked in each frame, and worked out once: of a thousand things that is a thousand texts to read.
        if (_mixedAt.TryGetValue(index, out var isMixed)) return isMixed;
        var first = Entities.Count > 0 ? NumberOn(Entities[0], index) : null;
        return _mixedAt[index] = Values.Any(value => NumberIn(value, index) != first);
    }

    /// <summary>What it is on the entities, each value once: of ten thousand there may be two.</summary>
    public IReadOnlyCollection<string?> Values => _values ??= Value.IsMixed ? _unlike.Select(ValueOn).ToHashSet() : [Value.Json];
    private IReadOnlyCollection<string?>? _values;
    private readonly Dictionary<int, bool> _mixedAt = [];

    /// <summary>Gives all the entities one number of a vector; each keeps its others.</summary>
    public void SetNumber(IFieldEdit edit, int index, double number)
    {
        foreach (var entity in Entities) SetNumber(edit, entity, ValueOn(entity), index, number);
    }

    /// <summary>Moves a number on each entity by the same, so that they keep what they differ by.</summary>
    /// <param name="from">What each had when the drag began, from <see cref="ValueOn"/>.</param>
    /// <param name="index">Which number of a vector.</param>
    public void MoveBy(IFieldEdit edit, IReadOnlyList<string?> from, double by, int index = 0)
    {
        for (var each = 0; each < Entities.Count; each++)
            if (NumberIn(from[each], index) is { } number) SetNumber(edit, Entities[each], from[each], index, number + by);
    }

    /// <summary>Adds an item to the end of a list on each entity.</summary>
    /// <param name="json">Null for one as the last, or what the code begins one with in an empty list.</param>
    public void AddItem(IFieldEdit edit, string? json = null)
    {
        foreach (var entity in Entities)
        {
            var items = ItemsOn(entity);
            items.Add(json is not null ? Parsed(json) : items.Count > 0 && items[^1] is { } last ? last.DeepClone() : Parsed(NewItem()));
            Set(edit, entity, SceneJson.Of(items));
        }
    }

    public void RemoveItem(IFieldEdit edit, int index)
    {
        foreach (var entity in Entities)
        {
            MakePlace(edit, entity);
            edit.Remove(entity, PathOn(entity, Field.Key) + "/" + Json(index));
        }
    }

    /// <summary>Moves an item of a list to the place of another.</summary>
    public void MoveItem(IFieldEdit edit, int from, int to)
    {
        foreach (var entity in Entities)
        {
            var items = ItemsOn(entity);
            var item = items[from];
            items.RemoveAt(from);
            items.Insert(to, item);
            Set(edit, entity, SceneJson.Of(items));
        }
    }

    /// <summary>Whether a value is of the kind that the field holds: what is on the clipboard may be anything.</summary>
    public bool Takes(JsonNode? value)
    {
        if (IsReadOnly) return false;
        var kind = value?.GetValueKind() ?? JsonValueKind.Null;
        return Field.Shape switch
        {
            FieldShape.Switch => kind is JsonValueKind.True or JsonValueKind.False,
            FieldShape.Whole or FieldShape.Number => kind == JsonValueKind.Number,
            FieldShape.Text => kind == JsonValueKind.String,
            FieldShape.Choice => kind == JsonValueKind.String && Field.Choices.Any(choice => choice.Name == value!.GetValue<string>()),
            FieldShape.Vector or FieldShape.Turn or FieldShape.Colour => kind is JsonValueKind.Object or JsonValueKind.Array,
            FieldShape.Entity or FieldShape.Asset => kind is JsonValueKind.String or JsonValueKind.Null,
            FieldShape.List => kind == JsonValueKind.Array,
            FieldShape.Group => kind == JsonValueKind.Object,
            _ => true,
        };
    }

    /// <summary>Leaves the field to what is below again, or to the code.</summary>
    public void PutBack(IFieldEdit edit)
    {
        foreach (var entity in Entities) PutBack(edit, entity);
    }

    public void PutBack(IFieldEdit edit, Guid entity)
    {
        foreach (var key in _keys) edit.Remove(entity, PathOn(entity, key));
        RemoveFormer(edit, entity);
    }

    /// <summary>A number as a scene has it: whole ones with all their digits, others no longer than a <see langword="float"/>
    /// needs. What is no number is 0, as JSON has no word for it.</summary>
    public static string Json(double number)
    {
        const double MostWhole = 1L << 53;
        if (double.IsNaN(number)) return "0";
        if (number == Math.Truncate(number) && Math.Abs(number) <= MostWhole) return ((long)number).ToString(CultureInfo.InvariantCulture);
        return ((float)Math.Clamp(number, float.MinValue, float.MaxValue)).ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary><c>MaxSpeed</c>, <c>max_speed</c> and <c>_maxSpeed</c> are "Max speed"; "Max Speed" is what somebody wrote for people.</summary>
    public static string TitleOf(string name)
    {
        var title = new System.Text.StringBuilder();
        name = name.Trim('_');
        for (var index = 0; index < name.Length; index++)
        {
            var letter = name[index];
            if (letter == '_') title.Append(' ');
            else if (index == 0) title.Append(char.ToUpperInvariant(letter));
            else if (char.IsUpper(letter) && name[index - 1] is not ' ' and var before && !char.IsUpper(before)) title.Append(' ').Append(index + 1 < name.Length && char.IsUpper(name[index + 1]) ? letter : char.ToLowerInvariant(letter));
            else title.Append(letter);
        }
        return title.ToString();
    }

    private double? Number(string hint) => double.TryParse(Field.Hints.GetValueOrDefault(hint), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>A key may have a slash of its own, as the value "On/off" of a script has.</summary>
    private static string Within(string holder, string key) => holder.Length == 0 ? ScenePath.Of(key) : holder + "/" + ScenePath.Of(key);
    private string PathOf(string key) => Within(Holder, key);
    private string PathOn(Guid entity, string key) => Within(HolderOn(entity), key);

    private void SetNumber(IFieldEdit edit, Guid entity, string? value, int index, double number)
    {
        number = Math.Clamp(number, Least ?? double.NegativeInfinity, Most ?? double.PositiveInfinity);
        if (Field.Shape == FieldShape.Whole) number = Math.Round(number);
        var json = Json(number);
        var now = value is null ? null : Parsed(value);
        if (now is null && Field.Shape is FieldShape.Vector or FieldShape.Turn or FieldShape.Colour)
        {
            now = Parsed(EmptyOf(Field));
            // Before the code is read, nobody knows how a vector looks that the scene has not: a number alone would be none.
            if (now is null) return;
        }
        switch (now)
        {
            case JsonArray numbers:
                numbers[index] = Parsed(json);
                Set(edit, entity, SceneJson.Of(numbers));
                break;
            case JsonObject members:
                members[members.ElementAt(index).Key] = Parsed(json);
                Set(edit, entity, SceneJson.Of(members));
                break;
            default:
                Set(edit, entity, json);
                break;
        }
    }

    private static double? NumberIn(string? value, int index)
    {
        // A plain list or object of numbers is read without a tree being made of it: thousands may be asked for.
        const int MostBytes = 256;
        if (value is { Length: > 0 and < MostBytes / 3 } && value[0] is '[' or '{')
        {
            Span<byte> bytes = stackalloc byte[MostBytes];
            var json = new Utf8JsonReader(bytes[..System.Text.Encoding.UTF8.GetBytes(value, bytes)], new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            json.Read();
            for (var at = 0; json.Read() && json.TokenType is not (JsonTokenType.EndArray or JsonTokenType.EndObject); at++)
            {
                if (json.TokenType == JsonTokenType.PropertyName) json.Read();
                if (at == index) return json.TokenType == JsonTokenType.Number ? json.GetDouble() : null;
                json.Skip();
            }
            return null;
        }
        var node = value is null ? null : Parsed(value);
        if (node is JsonArray numbers) node = index < numbers.Count ? numbers[index] : null;
        else if (node is JsonObject members) node = index < members.Count ? members.ElementAt(index).Value : null;
        return node is JsonValue one && one.GetValueKind() == JsonValueKind.Number ? one.GetValue<double>() : null;
    }

    private JsonArray ItemsOn(Guid entity) => ValueOn(entity) is { } value && Parsed(value) is JsonArray items ? items : [];

    /// <summary>What is in it under a name or a number, for a field that the document does not hold itself; of several names an object
    /// of those that are there.</summary>
    private string? PartOn(Guid entity, string[] keys)
    {
        switch (ValueOn(entity) is { } value ? Parsed(value) : null)
        {
            case JsonArray items: return int.TryParse(keys[0], CultureInfo.InvariantCulture, out var index) && index < items.Count ? SceneJson.Of(items[index]) : null;
            case JsonObject members when keys.Length == 1: return members[keys[0]] is { } member ? SceneJson.Of(member) : null;
            case JsonObject members when keys.Any(members.ContainsKey): return SceneJson.Of(new JsonObject(keys.Where(members.ContainsKey).Select(key => KeyValuePair.Create(key, members[key]?.DeepClone()))));
            default: return null;
        }
    }

    /// <summary>Makes the field's own name the place of what is in it: what stands under a former one is moved there, and a list
    /// that the document has not is written, as only then an item of it has a place.</summary>
    private void MakePlace(IFieldEdit edit, Guid entity)
    {
        _within?.MakePlace(edit, entity);
        if (_keys.Length > 1 || Owner.Json(entity, PathOn(entity, Field.Key)) is not null) return;
        if ((WrittenOn(entity) ?? (Field.Shape == FieldShape.List ? ValueOn(entity) : null)) is not { } value) return;
        edit.Set(entity, PathOn(entity, Field.Key), value);
        RemoveFormer(edit, entity);
    }

    private void RemoveFormer(IFieldEdit edit, Guid entity)
    {
        foreach (var key in _formerKeys)
            if (Owner.Json(entity, PathOn(entity, key)) is not null) edit.Remove(entity, PathOn(entity, key));
    }

    /// <summary>The least a scene can hold for the field, for one that has to be given and has no value yet.</summary>
    public string Empty => EmptyOf(Field);

    /// <summary>What an item begins as: what the code says, or the least a scene can hold.</summary>
    private string NewItem() => Field.Item is { } item ? item.Default ?? EmptyOf(item) : "null";

    private string EmptyOf(FieldDescription field) => field.Shape switch
    {
        FieldShape.Switch => "false",
        FieldShape.Whole or FieldShape.Number or FieldShape.Flags => "0",
        FieldShape.Text => "\"\"",
        FieldShape.Choice => field.Choices is [var first, ..] ? SceneJson.Text(first.Name) : "0",
        FieldShape.Vector when field.Of == typeof(Vector2).FullName => "[0,0]",
        FieldShape.Vector when field.Of == typeof(Vector3).FullName => "[0,0,0]",
        FieldShape.Vector when field.Of == typeof(Vector4).FullName => "[0,0,0,0]",
        FieldShape.Turn => "[0,0,0,1]",
        FieldShape.Colour => "{" + string.Join(",", ColourKeys.Select(key => $"\"{key}\":1")) + "}",
        FieldShape.List => "[]",
        FieldShape.Group => "{}",
        _ => "null",
    };

    /// <param name="valueOf">What it is on an entity that has this written.</param>
    private FieldValue Read(Func<Guid, string?, string?> valueOf)
    {
        if (Entities.Count == 0) return default;
        string? first = null;
        var (isMixed, isWritten) = (false, false);
        for (var index = 0; index < _unlike.Count && !(isMixed && isWritten); index++)
        {
            var written = WrittenOn(_unlike[index]);
            isWritten |= written is not null;
            if (isMixed) continue;
            var value = valueOf(_unlike[index], written);
            if (index == 0) first = value;
            else isMixed = !Same(first, value);
        }
        return new(first, isMixed, isWritten);
    }

    /// <summary>Whether the document itself has the value for one of the entities, under any name the field ever had.</summary>
    public bool IsWrittenOn(Guid entity) => WrittenOn(entity) is not null;

    /// <summary>Where a value of one key stands in a thing, as <c>scripts/0/Speed</c>.</summary>
    public string Path => PathOf(Field.Key);
    /// <summary>The same in one of them, where the first may have it at another place.</summary>
    public string PathOn(Guid entity) => PathOn(entity, Field.Key);

    /// <summary>Where its value stands in a thing: one path, <c>SpotLight3D/intensity</c>, or one for each number that has a key of its own.</summary>
    public IEnumerable<string> Paths => _keys.Select(PathOf);
    /// <summary>The same in one of them, where the first may have it at another place.</summary>
    public IEnumerable<string> PathsOn(Guid entity) => _keys.Select(key => PathOn(entity, key));

    /// <summary>All that its value may stand under: its keys now, and those it had.</summary>
    public IEnumerable<string> KeysEver => _keys.Concat(_formerKeys);

    private string? WrittenOn(Guid entity) => At(entity, _json);


    /// <summary>What is kept in one of the two places: under its own key, or else under one it had; for several keys an object of
    /// those that are there.</summary>
    private string? At(Guid entity, Func<Guid, string, string?> place)
    {
        if (_keys.Length == 1)
        {
            var value = place(entity, PathOn(entity, Field.Key));
            for (var index = 0; value is null && index < _formerKeys.Length; index++) value = place(entity, PathOn(entity, _formerKeys[index]));
            return value;
        }
        var there = new JsonObject();
        foreach (var key in _keys)
            if (place(entity, PathOn(entity, key)) is { } value) there[key] = Parsed(value);
        return there.Count == 0 ? null : SceneJson.Of(there);
    }

    /// <summary>A vector of which only some numbers are written, with the standard ones for the rest.</summary>
    private static string Filled(string written, string? standard)
    {
        var (all, given) = (Members(standard) ?? [], Members(written)!);
        foreach (var (key, value) in given) all[key] = value?.DeepClone();
        return SceneJson.Of(all);
    }

    /// <summary><c>MaxSpeed</c> is <c>max_speed</c>, <c>UVScale</c> is <c>uv_scale</c>, as the components' keys are made of the names in code.</summary>
    private static string SmallKeyOf(string name)
    {
        var key = new System.Text.StringBuilder(name.Length);
        for (var index = 0; index < name.Length; index++)
        {
            var isAfterSmall = index > 0 && (char.IsLower(name[index - 1]) || char.IsDigit(name[index - 1]));
            var endsCapitals = index > 0 && char.IsUpper(name[index - 1]) && index + 1 < name.Length && char.IsLower(name[index + 1]);
            if (char.IsUpper(name[index]) && (isAfterSmall || endsCapitals)) key.Append('_');
            key.Append(char.ToLowerInvariant(name[index]));
        }
        return key.ToString();
    }

    internal static bool Same(string? one, string? other) => one == other || one is not null && other is not null && JsonNode.DeepEquals(Parsed(one), Parsed(other));

    private static JsonObject? Members(string? json) => json is null ? null : Parsed(json) as JsonObject;

    private static JsonNode? Parsed(string json) => JsonNode.Parse(json, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
}

/// <summary>Finds what draws a field.</summary>
public sealed class FieldViews(IEditorContext editor)
{
    private readonly Dictionary<string, FieldView?> _made = [];

    /// <summary>The view for a field: one for its type or hint before one for its shape; null where no plugin brings one, and
    /// its text is shown.</summary>
    public FieldView? Of(FieldDescription field) => Of(field, null);

    /// <summary>The view for a row: one that asks for this very field before all others.</summary>
    public FieldView? Of(FieldRow row) => Of(row.Field, $"{row.Holder}/{row.Field.Key}");

    /// <summary>Whether a view asks for this very field, so that one can be shown whose shape no other view knows.</summary>
    public bool HasOwn(FieldRow row) => editor.Rows<FieldViewAttribute>().Any(view => view.Card.Values.ContainsKey("field") && AsksFor(view, row.Field, $"{row.Holder}/{row.Field.Key}") > 0);

    private FieldView? Of(FieldDescription field, string? place)
    {
        PluginRow? best = null;
        var most = 0;
        foreach (var row in editor.Rows<FieldViewAttribute>())
        {
            var asks = AsksFor(row, field, place);
            // One that could not be made, or threw while it drew, makes way for the next that does for the field.
            if (asks > most && !(_made.TryGetValue(row.Card.Id, out var made) && (made is null || PluginCalls.IsLeftOut(made)))) (best, most) = (row, asks);
        }
        if (best is null) return null;
        if (_made.GetValueOrDefault(best.Card.Id) is { } known) return known;
        return (_made[best.Card.Id] = editor.Make<FieldView>(best)) ?? Of(field, place);
    }

    /// <summary>Forgets those made, after a plugin came or went.</summary>
    public void Refresh() => _made.Clear();

    /// <summary>How much a view asks for that the field has; 0 where the field has not all of it.</summary>
    private static int AsksFor(PluginRow row, FieldDescription field, string? place)
    {
        const int ForShape = 1, ForHint = 2, ForType = 4, ForField = 8;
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
        if (values.TryGetValue("field", out var named))
        {
            if (place is null || !named.Split(' ').Contains(place)) return 0;
            asks += ForField;
        }
        return asks;
    }
}
