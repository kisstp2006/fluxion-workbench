// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>On an <see cref="IPreviewShape"/>: something that a file is looked at on, as a ball for a material.
/// <code>[PreviewShape("ball", "material3d", Icon = "Circle", Order = 1)]</code></summary>
/// <param name="kinds">The kinds of files (<see cref="Plugins.Scripting.AssetDescription.Kind"/>), with a space between each.</param>
public sealed class PreviewShapeAttribute(string id, string kinds) : RowAttribute(id)
{
    public string Kinds { get; } = kinds;
    /// <summary>In which way of looking at the world it can be seen, <c>2d</c> or <c>3d</c>; left out where it can in each.</summary>
    public string? Look { get; set; }
}

/// <summary>Puts what a file is looked at on into a world of its own. A material is put on all of it, whatever it had.</summary>
public interface IPreviewShape
{
    /// <summary>Puts it in, where it is made here.</summary>
    /// <param name="below">What all of it is to hang from.</param>
    void Put(GameWorld world, Entity below) { }
    /// <summary>The text of a scene that is put in, where it is in files: they are read over many frames. Null for none.</summary>
    byte[]? Scene => null;
    /// <summary>What is said while there is nothing to put in, as before a mesh was chosen; null where there is.</summary>
    string? Missing => null;
    /// <summary>Draws in the bar what is chosen of it, beside its button.</summary>
    void DrawChoice(PanelUi ui) { }
    /// <summary>Whether <see cref="DrawChoice"/> draws anything.</summary>
    bool HasChoice => false;
    /// <summary>Whether it can be made of a file that is held over the picture, as one that shows a model of the project.</summary>
    bool Takes(AssetEntry file) => false;
    /// <summary>Such a file was dropped.</summary>
    void Take(AssetEntry file) { }
    /// <summary>It would put in something else by now.</summary>
    event Action? Changed { add { } remove { } }
}

/// <summary>On any class of the plugin, or on a card: what a surface is looked at in, as the lamps of a studio or the sky of a day. It is a scene like any
/// other, with a camera whose <c>Exposure3D</c> the picture has. It is made for a thing a metre across that stands in its middle; for a larger one all of it
/// is that much larger.
/// <code>[PreviewSurroundings("studio", "surroundings/studio.json", Icon = "Lightbulb", Order = 1)]</code></summary>
/// <param name="file">The scene, a path beside the card.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class PreviewSurroundingsAttribute(string id, string file) : RowAttribute(id)
{
    public string File { get; } = file;
    /// <summary>It is made with a file of the project that the user picks, whose UUID stands where the scene has <c>$asset</c>: the endings of those that fit, with a space
    /// between each, as <c>.hdr</c> for the picture of a sky.</summary>
    public string? Endings { get; set; }
    /// <summary>A picture that the plugin brings, as the sky that the <c>SkyPicture3D</c> of the scene shows: its path beside the card.</summary>
    public string? Sky { get; set; }
}
