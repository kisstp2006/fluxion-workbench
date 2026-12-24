// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using Fluxion.Platform;

namespace Fluxion.Workbench.Commands;

/// <summary>What is done with the mouse, where a chord is no key.</summary>
public enum PointerAct { None, LeftClick, RightClick, MiddleClick, LeftDouble, LeftDrag, RightDrag, MiddleDrag, Wheel }

/// <summary>A key or an act of the mouse with what is held down: <c>Ctrl+Shift+P</c>, <c>Alt+LeftDrag</c>.</summary>
public readonly record struct Chord
{
    private const Mods Counted = Mods.Shift | Mods.Control | Mods.Alt | Mods.Super;
    private const char Between = '+';

    private static readonly (Mods Held, string Name)[] HeldNames = [(Mods.Control, "Ctrl"), (Mods.Shift, "Shift"), (Mods.Alt, "Alt"), (Mods.Super, "Win")];
    private static readonly Dictionary<Key, string> KeyNames = NamesOfKeys();
    private static readonly Dictionary<string, Key> KeysByName = KeyNames.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>A key as the window tells of it. Whether the caps lock is on does not count.</summary>
    public Chord(Key key, Mods held = Mods.None) => (Key, Held) = (key, held & Counted);

    public Chord(PointerAct pointer, Mods held = Mods.None) => (Pointer, Held) = (pointer, held & Counted);

    /// <summary>The key; <see cref="Key.Unknown"/> for an act of the mouse.</summary>
    public Key Key { get; } = Key.Unknown;
    public PointerAct Pointer { get; }
    public Mods Held { get; }

    /// <summary>Reads a chord as people write it, large and small letters alike.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out Chord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split(Between, StringSplitOptions.TrimEntries);
        var held = Mods.None;
        foreach (var part in parts[..^1])
        {
            var name = part.Equals("Control", StringComparison.OrdinalIgnoreCase) ? "Ctrl" : part;
            var found = Array.Find(HeldNames, each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Held;
            if (found == Mods.None) return false;
            held |= found;
        }
        if (KeysByName.TryGetValue(parts[^1], out var key)) chord = new(key, held);
        else if (Enum.TryParse<PointerAct>(parts[^1], ignoreCase: true, out var pointer) && pointer != PointerAct.None && !char.IsDigit(parts[^1][0])) chord = new(pointer, held);
        else return false;
        return true;
    }

    public static Chord Parse(string text) => TryParse(text, out var chord) ? chord : throw new FormatException($"\"{text}\" is no key: write it as Ctrl+Shift+P");

    /// <summary>As it stands in a file; <see cref="KeyMap.Written"/> writes it for a person.</summary>
    public override string ToString() => Written(act => act.ToString());

    internal string Written(Func<PointerAct, string> nameOf)
    {
        var held = Held;
        return string.Concat(HeldNames.Where(each => held.HasFlag(each.Held)).Select(each => each.Name + Between)) + (Pointer != PointerAct.None ? nameOf(Pointer) : KeyNames.GetValueOrDefault(Key, "?"));
    }

    private static Dictionary<Key, string> NamesOfKeys()
    {
        var names = new Dictionary<Key, string>
        {
            [Key.Apostrophe] = "'", [Key.Comma] = ",", [Key.Minus] = "-", [Key.Period] = ".", [Key.Slash] = "/", [Key.Semicolon] = ";", [Key.Equal] = "=",
            [Key.LeftBracket] = "[", [Key.Backslash] = "\\", [Key.RightBracket] = "]", [Key.GraveAccent] = "`", [Key.Escape] = "Esc",
            [Key.KpDecimal] = "NumDecimal", [Key.KpDivide] = "NumDivide", [Key.KpMultiply] = "NumMultiply", [Key.KpSubtract] = "NumMinus", [Key.KpAdd] = "NumPlus", [Key.KpEnter] = "NumEnter",
        };
        for (var digit = 0; digit <= 9; digit++) (names[Key.D0 + digit], names[Key.Kp0 + digit]) = (digit.ToString(), "Num" + digit);
        // The others are called as the key is. What is held down with others is no key of its own.
        foreach (var key in Enum.GetValues<Key>())
            if (key is not (Key.Unknown or >= Key.LeftShift and <= Key.RightSuper)) names.TryAdd(key, key.ToString());
        return names;
    }
}
