// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>What libraries of animations play, as the engine has them. A service of the plugin for the animations of models: who asks for it does without where that is off.</summary>
public interface IClips
{
    /// <summary>The clips and blends of a library, by their numbers; null while it is read, or where it cannot be had. It can be asked in each frame, and is the same list until the library is another.</summary>
    /// <param name="library">As a file of the game names it: <c>uid://…</c>, a path, or a model's <c>uid://…#animations</c>.</param>
    IReadOnlyList<ClipInfo>? Of(string library);

    /// <summary>Why a library cannot be had; null where nothing is wrong with it, or it is still read.</summary>
    string? FaultOf(string library) => null;
}

/// <param name="Seconds">How long it takes; a blend of several has no length of its own, which is 0.</param>
/// <param name="IsOnce">It stops at its end.</param>
public sealed record ClipInfo(string Name, double Seconds, bool IsOnce)
{
    /// <summary>It is a blend of several by a value.</summary>
    public bool IsBlend { get; init; }
}
