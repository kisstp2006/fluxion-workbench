// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;

namespace Fluxion.Workbench.Commands;

/// <summary>What the line at the window's foot says of the keys, read from one text of a file of words:
/// <c>"Click: pick · {keys:fluxion.view.frame}: look at it"</c>. A command is named in it in place of its keys, so that a person who has others
/// reads those.</summary>
public static partial class KeyHints
{
    private const string Between = " · ", BeforeWhat = ": ";

    /// <summary>The hints in a text. One whose command has no keys is left out, as there is nothing to press.</summary>
    public static IReadOnlyList<(string Keys, string Does)> In(string words, KeyMap map)
    {
        var hints = new List<(string Keys, string Does)>();
        foreach (var part in words.Split(Between))
        {
            var isWhole = true;
            var said = Named().Replace(part, named =>
            {
                var keys = map.Shown(named.Groups[1].Value);
                isWhole &= keys is not null;
                return Spaced(keys ?? "");
            });
            if (isWhole && said.Split(BeforeWhat, 2) is [{ Length: > 0 } pressed, var does]) hints.Add((char.ToUpper(pressed[0], CultureInfo.CurrentCulture) + pressed[1..], does));
        }
        return hints;
    }

    /// <summary>A chord as it stands at the foot, where a plus between its keys would look like one to press.</summary>
    public static string Spaced(string keys) => Joined().Replace(keys, " ");

    [GeneratedRegex(@"\{keys:([^{}]+)\}")]
    private static partial Regex Named();

    /// <summary>A plus between two keys, and not the key of that name.</summary>
    [GeneratedRegex(@"(?<=.)\+(?=.)")]
    private static partial Regex Joined();
}
