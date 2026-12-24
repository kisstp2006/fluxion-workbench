// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Platform;
using Fluxion.Plugins.Kernel;
using Fluxion.Rhi;
using Fluxion.Workbench.Docking;

namespace Fluxion.Editor.Api;

/// <summary>On a <see cref="ViewLook"/>: a way to look at a scene, one of the buttons over the view.
/// <code>[ViewLook("3d", Title = "3D", Needs = "Renderer3D")]</code></summary>
public sealed class ViewLookAttribute(string id) : RowAttribute(id)
{
    /// <summary>The engine's plugin without which a project has no use for it: it is then not offered, nor its code loaded.</summary>
    public string? Needs { get; set; }
}

/// <summary>On a <see cref="ViewTool"/>: a tool of the view.</summary>
public sealed class ViewToolAttribute(string id) : RowAttribute(id)
{
    /// <summary>The looks it works in, by their ids with a space between each; all where it is left out.</summary>
    public string? Looks { get; set; }
    /// <summary>Where its keys are looked up while it is in hand, before those of the view, as <c>view.tiles</c>.</summary>
    public string? KeyPlace { get; set; }
    /// <summary>The component a picked thing needs for it, as <c>TileMap</c>; offered always where it is left out.</summary>
    public string? Component { get; set; }
}

/// <summary>On a <see cref="ViewHandle"/>: what can be seized on a picked thing with this component.</summary>
public sealed class ViewHandleAttribute(string id, string component) : RowAttribute(id)
{
    public string Component { get; } = component;
    public string? Looks { get; set; }
}

/// <summary>On a class that is an <see cref="IViewOverlay"/>: something drawn over the view that can be switched on and off, as a grid.</summary>
public sealed class ViewOverlayAttribute(string id) : RowAttribute(id)
{
    public string? Looks { get; set; }
    /// <summary>It is on until somebody switches it off.</summary>
    public bool IsOn { get; set; }
}

/// <summary>A view of a scene in the window. Points are in pixels from its upper left corner.</summary>
public interface IView
{
    ISceneDocument Scene { get; }
    ViewLook Look { get; }
    /// <summary>The id of the look's row.</summary>
    string LookId { get; }
    ViewTool? Tool { get; }
    /// <summary>In pixels of the screen.</summary>
    int Width { get; }
    int Height { get; }
    /// <summary>How many pixels a unit of the interface has, for what is drawn over the picture to be as large as all else.</summary>
    float Scale { get; }

    void UseLook(string id);
    /// <param name="id">The id of the tool's row; null for picking alone.</param>
    void UseTool(string? id);
    /// <summary>Has it drawn again. Nothing is drawn while nobody asks.</summary>
    void Redraw();
}

/// <summary>The views that are open. Service.</summary>
public interface IViews
{
    IReadOnlyList<IView> All { get; }
    /// <summary>The one worked in last.</summary>
    IView? Active { get; }
    event Action? Changed;
}

/// <summary>Something met at a point of a view.</summary>
/// <param name="Entity">The very thing, which may be deep in an instance.</param>
/// <param name="At">Where in the world it was met.</param>
/// <param name="Distance">From the camera; 0 in a flat look.</param>
public readonly record struct ViewHit(Guid Entity, Vector3 At, float Distance);

/// <summary>A line through the world that a point of the view stands for.</summary>
public readonly record struct ViewRay(Vector3 From, Vector3 Along);

/// <summary>A box in the world.</summary>
public readonly record struct ViewBounds(Vector3 Least, Vector3 Most)
{
    public Vector3 Middle => (Least + Most) / 2;
    public Vector3 Size => Most - Least;
    public ViewBounds With(ViewBounds other) => new(Vector3.Min(Least, other.Least), Vector3.Max(Most, other.Most));
}

/// <summary>A way the camera of a view is moved by hand.</summary>
public enum ViewMove { TurnAbout, Slide, Nearer, Look }

/// <summary>A way to look at a scene: it draws the world, has the camera, and knows what is under the pointer. One is made for
/// each view.</summary>
public abstract class ViewLook : IDisposable
{
    /// <summary>Whether it is flat: depth is then no question of tools and handles.</summary>
    public abstract bool IsFlat { get; }

    /// <summary>Draws the world with the project's own settings into a picture of the view's size.</summary>
    /// <returns>Whether the picture is done. Else it is drawn once more, as while something is still being loaded.</returns>
    public abstract bool Draw(IView view, Texture target);

    /// <summary>What is under a point, the nearest first, hidden things left out.</summary>
    public abstract IReadOnlyList<ViewHit> PickAt(IView view, Vector2 point);

    /// <summary>What is seen inside a box.</summary>
    public abstract IReadOnlyList<Guid> PickIn(IView view, PixelBox box);

    /// <summary>The room an entity takes in the world, without what hangs from it; null for one that is nowhere.</summary>
    public abstract ViewBounds? BoundsOf(IView view, Guid entity);

    public abstract ViewRay RayAt(IView view, Vector2 point);

    /// <summary>Where a place of the world is in the view; null behind the camera.</summary>
    public abstract Vector2? ToView(IView view, Vector3 place);

    /// <summary>How long in the world a pixel is at a place, so that handles keep their size.</summary>
    public abstract float PixelAt(IView view, Vector3 place);

    /// <summary>Moves the camera.</summary>
    /// <param name="by">Pixels the pointer went, or notches of the wheel.</param>
    /// <param name="at">Where the pointer is: what is under it stays under it.</param>
    public abstract void Move(IView view, ViewMove move, Vector2 by, Vector2 at);

    /// <summary>Flies: right, up and forward in units a second. Flat looks need not.</summary>
    public virtual void Fly(IView view, Vector3 speed, float seconds) { }

    /// <summary>Has the camera look at a box, all of it in sight.</summary>
    public abstract void Frame(IView view, ViewBounds bounds);

    /// <summary>Where the camera is, as text for the next time; <see cref="Load"/> takes it.</summary>
    public abstract string Save();
    public abstract void Load(string camera);

    /// <summary>Lets go of large things on the card while the game needs the room; the next <see cref="Draw"/> makes them again.</summary>
    public virtual void GiveUpPictures() { }

    public virtual void Dispose() { }
}

public enum ViewPointerKind { Moved, Pressed, Dragged, Released, Left }

/// <summary>What the pointer does in a view.</summary>
/// <param name="Start">Where it was pressed.</param>
public readonly record struct ViewPointer(ViewPointerKind Kind, Vector2 At, Vector2 Start, MouseButton Button, Mods Held, bool IsDouble = false)
{
    public bool Shift => Held.HasFlag(Mods.Shift);
    public bool Control => Held.HasFlag(Mods.Control);
    public bool Alt => Held.HasFlag(Mods.Alt);
}

/// <summary>A tool in hand: it is told of the pointer before the handles and picking.</summary>
public abstract class ViewTool : IDisposable
{
    /// <summary>What the mouse and the held keys do now, for the line under the view; null for nothing to say.</summary>
    public virtual string? Hint(IView view, Mods held) => null;

    public virtual void Begin(IView view) { }
    public virtual void End(IView view) { }

    /// <returns>Whether it was for the tool: else the handles get it, and then picking.</returns>
    public abstract bool Handle(IView view, in ViewPointer pointer);

    /// <summary>Puts back what an unfinished drag did, on Esc.</summary>
    /// <returns>False where there was none.</returns>
    public virtual bool Cancel(IView view) => false;

    public virtual void Draw(IView view, IViewPen pen) { }

    public virtual void Dispose() { }
}

/// <summary>What can be seized on a picked thing: a lamp's reach, the side of a box.</summary>
public abstract class ViewHandle
{
    /// <param name="entity">A picked entity with the component.</param>
    /// <param name="hot">The grip under the pointer or in hand; -1 for none.</param>
    public abstract void Draw(IView view, Guid entity, IViewPen pen, int hot);

    /// <summary>The grip at a point; -1 for none.</summary>
    public abstract int GripAt(IView view, Guid entity, Vector2 point);

    /// <summary>A grip was seized: what the drag is worked out from is read here, before anything of it is moved. The same
    /// object is told of the whole drag.</summary>
    public virtual void Begin(IView view, Guid entity, int grip, in ViewPointer pointer) { }

    /// <summary>Moves a grip. All of a drag is in one edit, and worked out from where it began.</summary>
    public abstract void Drag(IView view, Guid entity, int grip, in ViewPointer pointer, ISceneEdit edit);
}

public interface IViewOverlay
{
    void Draw(IView view, IViewPen pen);
}

/// <summary>Draws over a view's picture, sharp at any size. Colours are the theme's, by their names.</summary>
public interface IViewPen
{
    /// <summary>A line in the world.</summary>
    /// <param name="width">In units of the interface.</param>
    /// <param name="isHidden">It is drawn faintly where something stands before it, else as if nothing did.</param>
    void Line(Vector3 from, Vector3 to, Color colour, float width = 1, bool isHidden = false);
    void Triangle(Vector3 a, Vector3 b, Vector3 c, Color colour);
    /// <summary>A line in the view.</summary>
    void Line(Vector2 from, Vector2 to, Color colour, float width = 1);
    void Fill(PixelBox box, Color colour);
    void Outline(PixelBox box, Color colour, float width = 1);
    /// <summary>A square grip in the view, as large as grips are everywhere.</summary>
    void Grip(Vector2 at, Color colour, bool isHot);
    void Text(Vector2 at, string words, Color colour);
    void Icon(Vector2 at, string icon, Color colour, float size = 16);
    Color Ink(string name);
}
