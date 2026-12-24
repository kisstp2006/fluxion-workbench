// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench;

/// <summary>What a part of the line at the window's foot is like, which gives it its colour.</summary>
public enum StatusTone { Plain, Accent, Done, Warning, Fault }

/// <summary>A part of the line at the window's foot, with a sign and a colour of its own.</summary>
/// <param name="Icon">In place of its row's.</param>
public sealed record StatusWord(string Text, string? Icon = null, StatusTone Tone = StatusTone.Plain)
{
    internal Color? InkOf(Shades shades) => Tone switch
    {
        StatusTone.Accent => shades.Accent,
        StatusTone.Done => shades.Done,
        StatusTone.Warning => shades.Warning,
        StatusTone.Fault => shades.Fault,
        _ => null,
    };
}

/// <summary>What the keys do for as long as something goes on, as while a game runs. It stands at the window's foot in place of what the
/// panel says there.</summary>
/// <param name="Title">What goes on, in the accent's colour.</param>
public sealed record StatusHints(string Title, string? Icon, params IReadOnlyList<(string Keys, string Does)> Hints);
