// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>What a scene is seen in that is no whole world itself, as a prefab: in another scene's light, or in all of another scene, in the place of an
/// instance there. Nothing of it is ever picked, changed or saved with the scene.
/// <code>scene.Surroundings = new(room.Path, lampInTheRoom);</code></summary>
/// <param name="Scene">The whole path of the other scene.</param>
/// <param name="Instance">The instance there in whose place it stands, which may be inside of another; null for no more than the light.</param>
/// <param name="Light">What makes up the light, as <see cref="ViewLookAttribute.Light"/> says it; needed where there is no instance.</param>
public sealed record Surroundings(string Scene, Guid? Instance = null, string Light = "");

/// <summary>Lends the light of a scene to a world that has none of its own, as that of a preview. Service.</summary>
public interface ISceneLight
{
    /// <summary>A scene of only what gives a scene its light, saved or not, as one thing that is switched off with all the rest hanging from it. It is written
    /// beside the window.</summary>
    /// <param name="scene">The whole path of the scene.</param>
    /// <param name="light">What makes up the light, as <see cref="ViewLookAttribute.Light"/> says it.</param>
    /// <returns>Null for a scene that cannot be read.</returns>
    Task<byte[]?> Of(string scene, string light);
}
