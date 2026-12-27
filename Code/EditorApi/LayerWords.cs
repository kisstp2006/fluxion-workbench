// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Reflection;
using Fluxion.Core.Project;
using Fluxion.Plugins.Kernel;
using Fluxion.Plugins.Scripting;

namespace Fluxion.Editor.Api;

/// <summary>What the layers are called that the bits of a number stand for (<see cref="Core.Scripting.LayersOfAttribute"/>): as the project
/// names them, by the engine's own name for those that it has a use of, and by their number otherwise.</summary>
public sealed class LayerWords(PartLooks looks, Words words, IProject? project = null)
{
    /// <summary>What says of a whole number that its bits are layers.</summary>
    public const string Hint = "layersOf";
    /// <summary>As many as such a number has bits.</summary>
    public const int Count = LayerList.MaxLayers;

    private static readonly Dictionary<LayerKind, ChoiceDescription[]> Reserved = Enum.GetValues<LayerKind>().ToDictionary(kind => kind,
        kind => typeof(LayerNames).GetField(kind.ToString())!.GetCustomAttributes<ReservedLayerAttribute>()
            .Select(own => new ChoiceDescription(own.Name.ToLowerInvariant().Replace(' ', '_'), own.Layer, [])).ToArray());

    /// <summary>The layers of a kind that the engine has a use of its own for, by the names that a plugin has words for.</summary>
    public static IReadOnlyList<ChoiceDescription> ReservedOf(LayerKind kind) => Reserved[kind];

    /// <summary>The kind of layers that a field's bits are; null for one that is no such number.</summary>
    public static LayerKind? KindOf(FieldDescription? field) => Enum.TryParse<LayerKind>(field?.Hints.GetValueOrDefault(Hint), out var kind) ? kind : null;

    /// <summary>What a layer, counted from nought, is called; null for one without a name.</summary>
    /// <param name="part">The component that the field is of, whose plugin has the words for the engine's names.</param>
    public string? NameOf(string part, LayerKind kind, int layer)
    {
        if (Array.Find(Reserved[kind], own => own.Value == layer) is { } reserved) return looks.TitleOf(part, reserved);
        return project is { IsOpen: true } && project.File.Settings<LayerNames>().Of(kind)[layer] is { Length: > 0 } name ? name : null;
    }

    /// <summary>The layers of a number in words: "Walls, Player", "All", "All but 3".</summary>
    public string Of(string part, LayerKind kind, uint layers)
    {
        if (layers == 0) return words["fluxion.thing.layers.none"];
        if (layers == uint.MaxValue) return words["fluxion.thing.layers.all"];
        // The fewer are named: those that it has, or those that it has not.
        var isMost = uint.PopCount(layers) > Count / 2;
        var told = isMost ? ~layers : layers;
        var names = string.Join(", ", Enumerable.Range(0, Count).Where(layer => (told & 1u << layer) != 0)
            .Select(layer => NameOf(part, kind, layer) ?? (layer + 1).ToString(CultureInfo.InvariantCulture)));
        return isMost ? words.Say("fluxion.thing.layers.all-but", ("names", names)) : names;
    }
}
