// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fluxion.Workbench.Settings;

/// <summary>What a setting is shown and written as.</summary>
public enum SettingShape { Switch, Whole, Number, Text, Choice, Colour, File, Folder }

/// <summary>A value a person can choose, with all that a page needs to show it. The value itself is that of the nearest file
/// that has one: the project's, the user's, a plugin's, and at last the standard one.</summary>
public abstract class Setting
{
    private protected Setting(string id) => Id = id;

    public string Id { get; }
    /// <summary>The page it stands on, by that page's id.</summary>
    public string Page { get; init; } = "";
    /// <summary>Others it stands on too, as what counts for two kinds of views.</summary>
    public IReadOnlyList<string> AlsoOn { get; init; } = [];
    public string Group { get; init; } = "";
    public int Order { get; init; }
    public string Title { get => field ?? RowValues.FromId(Id); init; }
    /// <summary>The words over the settings of its group: its plugin's, or the window's own.</summary>
    public string GroupTitle(Words words) => words.Find($"{PluginId}.{Group}") ?? words.Find(Group) ?? RowValues.FromId(Group);
    public string? Tip { get; init; }
    /// <summary>What stands beside its switch, in place of on and off.</summary>
    public string? Says { get; init; }
    public abstract SettingShape Shape { get; }
    /// <summary>The least and the most a number may be; a value outside is taken as the nearest inside.</summary>
    public (double Least, double Most) Range { get; init; } = (double.NegativeInfinity, double.PositiveInfinity);
    /// <summary>How far one step of an arrow goes; 0 leaves it to the page.</summary>
    public double Step { get; init; }
    public string? Unit { get; init; }
    public IReadOnlyList<SettingChoice> Choices { get; init; } = [];
    /// <summary>The choices stand side by side.</summary>
    public bool AsButtons { get; init; }
    public bool AfterRestart { get; init; }
    /// <summary>The id it had before; empty for none.</summary>
    public string Formerly { get; init; } = "";
    /// <summary>The plugin that gives it; empty for the program itself.</summary>
    public string PluginId { get; init; } = "";

    /// <summary>Raised when the value has become another, wherever that came from.</summary>
    public event Action? Changed;

    internal SettingStore? Store { get; set; }
    /// <summary>What it is until somebody chooses otherwise, as its file would say it.</summary>
    public abstract JsonNode? Standard { get; }

    internal bool IsOn(string page) => Page == page || AlsoOn.Contains(page);

    /// <summary>Whether a value from a file is one of this setting.</summary>
    internal abstract bool CanBe(JsonNode? value);

    /// <summary>Takes the value a file has, or the standard one where it cannot be that.</summary>
    internal abstract void Take(JsonNode? value);

    /// <summary>Whether all that is said of it is the same as of another.</summary>
    internal bool IsAs(Setting other) =>
        (GetType(), Id, Page, Group, Order, Title, Tip, Says, AsButtons) == (other.GetType(), other.Id, other.Page, other.Group, other.Order, other.Title, other.Tip, other.Says, other.AsButtons)
        && (Shape, Range, Step, Unit, AfterRestart, Formerly, PluginId) == (other.Shape, other.Range, other.Step, other.Unit, other.AfterRestart, other.Formerly, other.PluginId)
        && Choices.SequenceEqual(other.Choices) && AlsoOn.SequenceEqual(other.AlsoOn) && JsonNode.DeepEquals(Standard, other.Standard);

    private protected void Raise() => Changed.Tell();
}

/// <summary>Something that can be chosen.</summary>
/// <param name="Name">What the file holds.</param>
/// <param name="Title">What people read.</param>
public sealed record SettingChoice(string Name, string Title);

/// <summary>A setting of a type: a <see langword="bool"/>, <see langword="int"/>, <see langword="double"/>, <see langword="string"/>,
/// a colour or an enum.
/// <code>
/// public static readonly Setting&lt;int> WheelLines = new("acme.view.wheel-lines", 3) { Range = (1, 20) };
/// </code>
/// It has its standard value until it is added to a <see cref="SettingStore"/>.</summary>
public sealed class Setting<T> : Setting where T : notnull
{
    private readonly SettingShape? _shape;

    public Setting(string id, T standard, SettingShape? shape = null) : base(id)
    {
        (StandardValue, Value, _shape) = (standard, standard, shape);
        if (typeof(T).IsEnum) Choices = [.. Enum.GetNames(typeof(T)).Select(name => new SettingChoice(name, RowValues.FromId(name)))];
    }

    public T StandardValue { get; }
    public T Value { get; private set; }

    public override SettingShape Shape => _shape ?? (typeof(T) == typeof(bool) ? SettingShape.Switch : typeof(T) == typeof(int) ? SettingShape.Whole
        : typeof(T) == typeof(double) ? SettingShape.Number : typeof(T) == typeof(Color) ? SettingShape.Colour : typeof(T).IsEnum ? SettingShape.Choice : SettingShape.Text);

    /// <summary>Gives it a value, in the user's file or the project's. A value it has without that is not written.</summary>
    public void Set(T value, SettingPlace place = SettingPlace.User) => (Store ?? throw new InvalidOperationException($"{Id} is in no store yet")).Set(this, Written(value), place);

    public override JsonNode? Standard => Written(StandardValue);

    internal override bool CanBe(JsonNode? value) => value is not null && TryRead(value, out _) && (Choices.Count == 0 || Choices.Any(choice => choice.Name.Equals(value.ToString(), StringComparison.OrdinalIgnoreCase)));

    internal override void Take(JsonNode? value)
    {
        var next = CanBe(value) && TryRead(value!, out var read) ? Kept(read) : StandardValue;
        if (EqualityComparer<T>.Default.Equals(Value, next)) return;
        Value = next;
        Raise();
    }

    private static JsonNode? Written(T value) => value switch
    {
        bool yes => yes,
        int whole => whole,
        double number => number,
        Color colour => colour.ToHex(),
        _ => value.ToString(),
    };

    private static bool TryRead(JsonNode node, out T value)
    {
        value = default!;
        if (node is not JsonValue json) return false;
        object? read = null;
        if (typeof(T) == typeof(bool)) read = json.TryGetValue(out bool yes) ? yes : null;
        else if (typeof(T) == typeof(int)) read = json.TryGetValue(out int whole) ? whole : null;
        else if (typeof(T) == typeof(double)) read = json.TryGetValue(out double number) ? number : json.TryGetValue(out int asWhole) ? (double)asWhole : null;
        else if (json.GetValueKind() == JsonValueKind.String && json.ToString() is var text)
        {
            if (typeof(T) == typeof(string)) read = text;
            else if (typeof(T) == typeof(Color)) read = Color.TryParse(text, out var colour) ? colour : null;
            else if (typeof(T).IsEnum) read = Enum.TryParse(typeof(T), text, ignoreCase: true, out var named) ? named : null;
        }
        if (read is null) return false;
        value = (T)read;
        return true;
    }

    private T Kept(T value) => value switch
    {
        int whole => (T)(object)(int)Math.Clamp(whole, Range.Least, Range.Most),
        double number => (T)(object)Math.Clamp(number, Range.Least, Range.Most),
        _ => value,
    };
}
