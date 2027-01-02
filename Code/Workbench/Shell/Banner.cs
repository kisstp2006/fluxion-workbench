// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;

namespace Fluxion.Workbench;

/// <summary>A bar below the title that stays until what it says is over, as that the program runs without some of its plugins.</summary>
/// <param name="Words">What it says, in one line.</param>
/// <param name="Title">What its button is called that ends it; null for a bar without one.</param>
public sealed record Banner(string Words, string? Title = null, Action? Run = null)
{
    public const float Height = 34;
    public string Icon { get; init; } = Icons.WarningTriangle;
}
