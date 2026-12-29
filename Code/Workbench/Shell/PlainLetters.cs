// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;

namespace Fluxion.Workbench;

/// <summary>Letters as they are compared when something is looked for: without capitals and accents, so that "ajto" finds "Ajtó". Each stays one letter, at its place.</summary>
public static class PlainLetters
{
    /// <summary>The Latin letters with marks, from À to ſ, each as the one that it is without: a program that knows no cultures cannot take the marks off by itself.</summary>
    private const string Unmarked =
        "aaaaaaæceeeeiiiiðnooooo×ouuuuyþß" + "aaaaaaæceeeeiiiiðnooooo÷ouuuuyþy" +
        "aaaaaaccccccccddddeeeeeeeeeegggggggghhhhiiiiiiiiiiĳĳjjkkkllllllllllnnnnnnnŋŋooooooœœrrrrrrssssssssttttttuuuuuuuuuuuuwwyyyzzzzzzs";
    private const char FirstMarked = 'À';

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static char Of(char letter) =>
        letter < FirstMarked ? letter is >= 'A' and <= 'Z' ? (char)(letter | ' ') : letter
        : letter - FirstMarked < Unmarked.Length ? Unmarked[letter - FirstMarked] : char.ToLowerInvariant(letter);

    /// <summary>What was typed, whose marks may stand behind their letters: the same object where it is plain already.</summary>
    public static string Of(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        return typed.All(static letter => Of(letter) == letter && !IsMark(letter)) ? typed : string.Concat(typed.Where(static letter => !IsMark(letter)).Select(Of));
    }

    private static bool IsMark(char letter) => letter is >= '\u0300' and <= '\u036F';

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void Write(ReadOnlySpan<char> text, Span<char> plain)
    {
        for (var index = 0; index < text.Length; index++) plain[index] = Of(text[index]);
    }

    /// <summary>Whether a word begins there: "Move forward", and each of the parts of MoveForward3D.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool StartsWord(ReadOnlySpan<char> text, int index)
    {
        if (index == 0) return true;
        var (before, letter) = (text[index - 1], text[index]);
        return char.IsLetterOrDigit(letter) && (!char.IsLetterOrDigit(before) || char.IsUpper(letter) && char.IsLower(before) || char.IsDigit(letter) && char.IsLetter(before));
    }

    /// <summary>Where a name has a word, rather at the start of one of its own; -1 where it has not.</summary>
    /// <param name="plain">What is looked for, as <see cref="Of(string)"/> gives it.</param>
    public static int PlaceOf(ReadOnlySpan<char> name, string plain)
    {
        var first = -1;
        for (var at = 0; at <= name.Length - plain.Length; at++)
        {
            var same = 0;
            while (same < plain.Length && Of(name[at + same]) == plain[same]) same++;
            if (same < plain.Length) continue;
            if (StartsWord(name, at)) return at;
            if (first < 0) first = at;
        }
        return first;
    }
}
