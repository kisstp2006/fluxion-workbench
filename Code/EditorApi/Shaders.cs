// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Plugins.Kernel;

namespace Fluxion.Editor.Api;

/// <summary>On an <see cref="IShaderKind"/>: a kind of shader files that games write. Such a file opens on the shaders' page, its mistakes stand among the problems,
/// and its values among the fields of whatever names it. What a word that the engine gives it means is said in the person's language by the words of the plugin
/// under the id of the row with <c>.word.ALBEDO</c> behind it, and else as the engine says it.
/// <code>
/// [ShaderKind("water-shader")]
/// public sealed class WaterShaders : IShaderKind { … }
/// </code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ShaderKindAttribute(string id) : RowAttribute(id);

public interface IShaderKind
{
    ShaderFileKind Kind { get; }
    /// <summary>The type of the fields that its pictures are chosen in.</summary>
    Type Picture { get; }
}
