// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Plugins.Kernel;
using Fluxion.Rhi;
using Fluxion.Workbench;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>On a <see cref="ViewLook"/>: a way to look at a scene, one of the buttons over the view.
/// <code>[ViewLook("3d", Title = "3D", Needs = "Renderer3D")]</code></summary>
public sealed class ViewLookAttribute(string id) : RowAttribute(id)
{
    /// <summary>The engine's plugin without which a project has no use for it: it is then not offered, nor its code loaded.</summary>
    public string? Needs { get; set; }
    /// <summary>The components that make a scene one for this look, with a space between each: a scene opens in the look it has most of.</summary>
    public string? Parts { get; set; }
    /// <summary>The components its worlds are seen through, with a space between each. A scene that has one opens in this look even if it has more of
    /// another's, as a game with much written over its world does.</summary>
    public string? Cameras { get; set; }
    /// <summary>The components that give a world its light and what is behind it, with a space between each: what a scene without its own is lent of another
    /// (<see cref="Surroundings.Light"/>).</summary>
    public string? Light { get; set; }
}

/// <summary>On a <see cref="ViewTool"/>: a tool of the view.</summary>
public sealed class ViewToolAttribute(string id) : RowAttribute(id)
{
    /// <summary>The looks it works in, by their ids with a space between each; all where it is left out.</summary>
    public string? Looks { get; set; }
    /// <summary>Where its keys are looked up while it is in hand, before those of the view, as <c>view.tiles</c>.</summary>
    public string? KeyPlace { get; set; }
    /// <summary>The component a picked thing needs for it in the scene's own file, as <c>TileMap</c>: what is inside an instance is worked on in the scene that
    /// the instance is of. Offered always where it is left out.</summary>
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
    /// <summary>Its switch stands in the bar over the view, and not only in the menu of all that can be shown.</summary>
    public bool InBar { get; set; }
    /// <summary>It has no switch and is never off, as a warning that all that is done now is recorded.</summary>
    public bool IsAlways { get; set; }
}

/// <summary>On a <see cref="ViewCover"/>: what can stand in a view in the place of the scene that is edited there, as the picture of the running game.
/// <code>[ViewCover("game")] public sealed class GameCover(GameScreen screen) : ViewCover { … }</code></summary>
public sealed class ViewCoverAttribute(string id) : RowAttribute(id);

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
    /// <summary>Whether an overlay is switched on, by the id of its row.</summary>
    bool Shows(string overlay);
    /// <summary>Switches one on or off, in every view.</summary>
    void Show(string overlay, bool isShown) { }
    /// <summary>How fast its camera flies, in metres a second.</summary>
    double FlySpeed { get; }
    /// <summary>How far apart the places are to which a hand moves things, in the units of the look, as it is set in the bar over the view; nought where they go anywhere.</summary>
    /// <param name="held">Ctrl turns it the other way round.</param>
    float MoveStep(Mods held) => 0;
    /// <summary>Has it drawn again. Nothing is drawn while nobody asks.</summary>
    void Redraw();
    /// <summary>Turns its camera to a side of the world, in the time that the person has chosen for it.</summary>
    /// <param name="side">The way from what is looked at to the camera, one long.</param>
    void LookFrom(Vector3 side)
    {
        Look.LookFrom(this, side);
        Redraw();
    }
    /// <summary>Has only what is drawn over its picture be drawn again, as handles.</summary>
    void RedrawOver() => Redraw();
    /// <summary>How many times what it shows has changed since it was opened: by it a look tells a picture that is old from one that is only not at
    /// rest yet.</summary>
    int Changes => 0;
    /// <summary>Whether it is the one a person works in, where several are in sight.</summary>
    bool IsWorkedIn => true;
    /// <summary>Where a new thing goes: under the pointer while that is over the view, else in the middle of what is seen; on what is
    /// there, or on the ground.</summary>
    Vector3 PlaceHere => default;
    /// <summary>Has only what covers it draw its picture again after so many seconds, and the window around that shown as it is: see <see cref="ViewCover.DrawPicture"/>.</summary>
    void WakeCover(double seconds) { }
    /// <summary>Whether its tab is the one of its stack that is seen.</summary>
    bool IsInSight => true;
    /// <summary>Has it be the one of its stack that is seen, without giving it the keys.</summary>
    /// <returns>What has the page that was seen there come back, where the view is still seen in its place; null where it was in sight already.</returns>
    Action? ComeForward() => null;
    /// <summary>Brings it to the front and gives the mouse and the keys to another program that is seen in it: see <see cref="Shell.GiveInput"/>.</summary>
    void GiveInput(IInputTaker taker) { }
    /// <summary>Has it be seen from a place, as from where a running game is seen: in the look that it has, or in another where that is of no such world.</summary>
    /// <returns>False where there is no look for it.</returns>
    bool StandAt(in ViewStand stand) => false;
    /// <summary>What the pointer is at in the world, or was as the menu of the view was opened there; null while it is elsewhere, so that
    /// a command from a menu of the window is not taken for one at that place.</summary>
    Vector3? PointedPlace => null;
}

/// <summary>The views that are open. Service.</summary>
public interface IViews
{
    IReadOnlyList<IView> All { get; }
    /// <summary>The one worked in last.</summary>
    IView? Active { get; }

    /// <summary>The views in which something can stand in the place of a scene: those of <see cref="All"/>, and in a project whose scenes no look can show those
    /// that have none. These have no <see cref="IView.Look"/> to ask.</summary>
    IReadOnlyList<IView> Places => All;
    /// <summary>The one of <see cref="Places"/> worked in last.</summary>
    IView? ActivePlace => Active;

    event Action? Changed;

    /// <summary>Has a scene be seen in a look: now, or as soon as its view is there again, as after the engine was made anew.</summary>
    /// <param name="look">The id of a <see cref="ViewLookAttribute"/>'s row.</param>
    void UseLook(ISceneDocument scene, string look);
}

/// <summary>Stands in a view in the place of its scene, as the picture of the running game does, for as long as it says so. Nothing of the scene is drawn
/// or worked in there meanwhile, and all is as it was once it goes. One is made for each view.</summary>
public abstract class ViewCover : IDisposable
{
    /// <summary>Whether its bar stands in the place of the view's own, which it may without covering the scene.</summary>
    public abstract bool HasBar(IView view);

    /// <summary>What stands in that bar, which is open already.</summary>
    public abstract void DrawBar(IView view, PanelUi ui);

    /// <summary>Whether it covers the scene now. It has the view drawn anew (<see cref="IView.Redraw"/>) when that becomes otherwise.</summary>
    public abstract bool Covers(IView view);

    /// <summary>Draws it over all that is below the bar.</summary>
    public abstract void Draw(IView view, PanelUi ui);

    /// <summary>What is said over the scene while a game is played that is not seen there; null for that it runs.</summary>
    public virtual string? Note(IView view) => null;

    /// <summary>Goes on with its picture alone, as <see cref="Panel.DrawPicture"/>: after <see cref="IView.WakeCover"/>.</summary>
    public virtual void DrawPicture(IView view) { }

    /// <summary>Told of the pointer and the keys while it covers the scene, as <see cref="Panel.Handle"/>.</summary>
    /// <returns>Whether that was all it was for.</returns>
    public virtual bool Handle(IView view, in PanelInput input) => false;

    /// <summary>Where keys count while it covers the scene, as <see cref="Panel.KeyPlaces"/>. Those of the scene do not, of which nothing is seen.</summary>
    public virtual IReadOnlyList<string> KeyPlaces => [];

    /// <summary>What the pointer and the keys do now, for the line at the window's foot.</summary>
    public virtual IReadOnlyList<(string Keys, string Does)> Hints(IView view) => [];

    public virtual void Dispose() { }
}

/// <summary>Something met at a point of a view.</summary>
/// <param name="Entity">The very thing, which may be deep in an instance.</param>
/// <param name="At">Where in the world it was met.</param>
/// <param name="Distance">From the camera; 0 in a flat look.</param>
public readonly record struct ViewHit(Guid Entity, Vector3 At, float Distance)
{
    /// <summary>What the surface that was met is called, where the thing has several that can be given something of their own; null else.</summary>
    public string? Surface { get; init; }
}

/// <summary>A line through the world that a point of the view stands for.</summary>
public readonly record struct ViewRay(Vector3 From, Vector3 Along);

/// <summary>A box in the world.</summary>
public readonly record struct ViewBounds(Vector3 Least, Vector3 Most)
{
    public Vector3 Middle => (Least + Most) / 2;
    public Vector3 Size => Most - Least;
    public ViewBounds With(ViewBounds other) => new(Vector3.Min(Least, other.Least), Vector3.Max(Most, other.Most));
}

/// <summary>Where a thing is, how it is turned and how large it is, in the world.</summary>
/// <param name="Angle">Its turn in a flat look, in radians, clockwise on the screen; it counts past a whole turn.</param>
public readonly record struct ViewPlace(Vector3 Position, Quaternion Rotation, Vector3 Scale, float Angle = 0)
{
    public static ViewPlace At(Vector3 position) => new(position, Quaternion.Identity, Vector3.One);
}

/// <summary>From where a world is seen, and how much of it.</summary>
/// <param name="IsFlat">It is a look at a world in 2D, whose place is the middle of what is seen.</param>
/// <param name="Distance">How far before it lies what it looks at.</param>
/// <param name="Height">How much of the world is seen there from the bottom to the top.</param>
public readonly record struct ViewStand(bool IsFlat, ViewPlace Place, float Distance, float Height);

/// <summary>The place of one thing while it is moved: read once, and written for each moment of the drag, whatever it hangs
/// from.</summary>
public interface IViewPlacing
{
    /// <summary>Where it was when this was asked for.</summary>
    ViewPlace Before { get; }
    /// <summary>The room it takes in its own space, before it is turned and scaled; null for a thing without a size.</summary>
    ViewBounds? Box { get; }
    /// <summary>Whether a box that is dragged makes the thing itself larger, as a picture or a control has a width, by writing
    /// <see cref="PutBox"/>; else it is scaled.</summary>
    bool HasSize => false;
    void PutBox(ISceneEdit edit, in ViewBounds box) { }
    /// <summary>What a person is told who would move it where something else gives it its place, as a row its controls; null where it can be moved.</summary>
    string? WhyItStays => null;
    /// <summary>Writes only what is another than before.</summary>
    void Put(ISceneEdit edit, in ViewPlace place);
}

/// <summary>How the world goes into a picture that has depth, without a jitter.</summary>
public readonly record struct ViewLens(Matrix4x4 View, Matrix4x4 Projection);

/// <summary>Words on a plate in the corner of a view, as which camera it is seen through.</summary>
/// <param name="More">Quieter words behind them.</param>
/// <param name="Ink">The colour of the icon, by its name in the theme.</param>
/// <param name="Keys">What ends it or does something with it, as a key looks: <c>Esc</c>.</param>
public readonly record struct ViewNote(string Icon, string Words, string? More = null, string? Ink = null, string? Keys = null);

/// <summary>Something of a look that stands in the bar over the view and is chosen from a list, as how near it is seen.</summary>
/// <param name="Id">Its name among the others of the look.</param>
public readonly record struct ViewChoice(string Id, string Icon, string Words, string Tip, IReadOnlyList<MenuItem> Entries);

/// <summary>A way the camera of a view is moved by hand.</summary>
public enum ViewMove { TurnAbout, Slide, Nearer, Look }

/// <summary>A way to look at a scene: it draws the world, has the camera, and knows what is under the pointer. One is made for
/// each view.</summary>
public abstract class ViewLook : IDisposable
{
    /// <summary>Where one stands who sees what a view shows, and which way they look: where a game begins that is played from here, and what a
    /// camera is put to. Null for a look without a place of its own, as that of a screen.</summary>
    public virtual ViewPlace? Eye(IView view) => null;

    /// <summary>Puts its camera to a place, for a look that has one: one as flat as itself.</summary>
    /// <returns>False for a look without a camera of its own.</returns>
    public virtual bool StandAt(IView view, in ViewStand stand) => false;

    /// <summary>Whether it is flat: depth is then no question of tools and handles.</summary>
    public abstract bool IsFlat { get; }

    /// <summary>Draws the world with the project's own settings into a picture of the view's size.</summary>
    /// <returns>Whether the picture is done. Else it is drawn once more, as while something is still being loaded.</returns>
    public abstract bool Draw(IView view, Texture target);

    /// <summary>How long until it is worth drawing again a picture that is not done, in seconds: more than none while it waits for
    /// what is made beside the window.</summary>
    public virtual double WaitsFor => 0;

    /// <summary>Goes on for a little with making ready what it draws with. It is asked each frame while the scene is still being opened, when there
    /// is nothing to draw yet, and the first picture is not held up then.</summary>
    public virtual void Prepare(IView view) { }

    /// <summary>Whether things can be turned in it. Where they cannot, the tool for it is not offered.</summary>
    public virtual bool CanTurn => true;

    /// <summary>What is under a point, the nearest first, hidden things left out.</summary>
    public abstract IReadOnlyList<ViewHit> PickAt(IView view, Vector2 point);

    /// <summary>What is seen inside a box.</summary>
    public abstract IReadOnlyList<Guid> PickIn(IView view, PixelBox box);

    /// <summary>The room an entity takes in the world, without what hangs from it; null for one that is nowhere.</summary>
    public abstract ViewBounds? BoundsOf(IView view, Guid entity);

    /// <summary>The same without the room that one with no shape of its own is given to be looked at, as a lamp; null for such a one.</summary>
    public virtual ViewBounds? ShapeOf(IView view, Guid entity) => BoundsOf(view, entity);

    public abstract ViewRay RayAt(IView view, Vector2 point);

    /// <summary>Where a place of the world is in the view; null behind the camera.</summary>
    public abstract Vector2? ToView(IView view, Vector3 place);

    /// <summary>How long in the world a pixel is at a place, so that handles keep their size.</summary>
    public abstract float PixelAt(IView view, Vector3 place);

    /// <summary>What handles are worked out with; null for a flat look.</summary>
    public virtual ViewLens? LensOf(IView view) => null;

    /// <summary>The place of a thing, to be moved; null for one that has none here, or is not written in the scene.</summary>
    public virtual IViewPlacing? PlacingOf(IView view, Guid entity) => null;

    /// <summary>Where a thing is, also one inside an instance; null for one that has no place here.</summary>
    public virtual ViewPlace? PlaceOf(IView view, Guid entity) => null;

    /// <summary>What the game is seen through from its start; null for a scene without a camera of this look.</summary>
    public virtual Guid? GameCamera(IView view) => null;

    /// <summary>The camera of the scene that all is seen through, as <see cref="ChosenCamera{TCamera}"/> has it; null while the look has its own, which is moved by hand.</summary>
    public virtual Guid? SeenThrough(IView view) => null;

    /// <summary>Has all be seen through a camera of the scene from now on, wherever that goes, or null through the look's own again.</summary>
    /// <returns>False where the thing is no camera of this look.</returns>
    public virtual bool SeeThrough(IView view, Guid? camera) => false;

    /// <summary>Has the scene be seen through the camera of the game from now on, whichever that is: with a film it is another with each cut.</summary>
    /// <returns>False where the look is not seen through cameras.</returns>
    public virtual bool SeeThroughGame(IView view) => false;

    /// <summary>Whether a thing is a camera of this look.</summary>
    public virtual bool IsCamera(IView view, Guid thing) => false;

    /// <summary>What a new thing that is put at a point hangs from; null for nothing.</summary>
    public virtual Guid? HolderAt(IView view, Vector2 point) => null;

    /// <summary>The components that put a new thing at a place of the world, as members of its JSON: <c>"Transform2D": { … }</c>.</summary>
    public virtual string? PlaceText(in ViewPlace place) => null;

    /// <summary>How high the next thing below a box is, for it to be let down there; null where there is none, as in a flat look.</summary>
    public virtual float? FloorBelow(IView view, Guid entity, ViewBounds bounds) => null;

    /// <summary>The same for many at once, as all that is picked, each as if the others stood where they do now.</summary>
    public virtual IReadOnlyList<float?> FloorsBelow(IView view, IReadOnlyList<(Guid Entity, ViewBounds Bounds)> things) => [.. things.Select(thing => FloorBelow(view, thing.Entity, thing.Bounds))];

    /// <summary>Shows what is picked, over the picture that is done.</summary>
    /// <param name="target">The picture, for a look that draws there by itself.</param>
    public virtual void DrawPicked(IView view, IReadOnlyList<Guid> picked, Texture target, IViewPen pen) { }

    /// <summary>Takes things of the scene, with all that hangs from them, as they stand in its world now, for <see cref="IViewPen.Figure"/> to draw them faintly when they stand elsewhere:
    /// over the last picture of the view, whatever camera the scene has at that moment.</summary>
    /// <returns>Null for a look that has no such.</returns>
    public virtual IViewFigure? TakeFigure(IView view, IReadOnlyList<Entity> things) => null;

    /// <summary>Draws what it took over the picture, below all lines, and lets go of what it took and is not among these: <see cref="TakenFigures{TFigure}"/> does that.</summary>
    /// <param name="figures">Each with its colour, in whose alpha it says how strong it is.</param>
    public virtual void DrawFigures(IView view, IReadOnlyList<(IViewFigure Figure, Color Colour)> figures, Texture target) { }

    /// <summary>How far away what is seen is at each pixel of the last picture, near things having the greater number; none
    /// where that is not known, and lines of the world are then never hidden.</summary>
    public virtual Texture Depth => default;

    /// <summary>What stands on plates in the upper left corner.</summary>
    public virtual IReadOnlyList<ViewNote> Notes(IView view) => [];

    /// <summary>What can be chosen of it, for the menu beside its name: cameras, sizes of the screen.</summary>
    public virtual IReadOnlyList<MenuItem> Choices(IView view) => [];

    /// <summary>What only this look can do at a point of the view, for the menu of the pointer there. It is asked as the menu opens.</summary>
    public virtual IReadOnlyList<MenuItem> DoneAt(IView view, Vector2 point) => [];

    /// <summary>What of it stands in the bar, before its own name.</summary>
    public virtual IReadOnlyList<ViewChoice> Bar(IView view) => [];

    /// <summary>Moves the camera.</summary>
    /// <param name="by">Pixels the pointer went, or notches of the wheel.</param>
    /// <param name="at">Where the pointer is: what is under it stays under it.</param>
    public abstract void Move(IView view, ViewMove move, Vector2 by, Vector2 at);

    /// <summary>Flies: right, up and forward in units a second. Flat looks need not.</summary>
    public virtual void Fly(IView view, Vector3 speed, float seconds) { }

    /// <summary>The way of the camera to a side of the world, from which it looks at what it looks at now. Called with a share of that way, from 0
    /// to 1, it puts the camera there. None for a look that has no sides.</summary>
    /// <param name="side">The way from what is looked at to the camera, one long.</param>
    public virtual Action<float>? WayTo(IView view, Vector3 side) => null;

    /// <summary>Has the camera look from a side at once: see <see cref="IView.LookFrom"/> for the time a person wants it to take.</summary>
    public void LookFrom(IView view, Vector3 side) => WayTo(view, side)?.Invoke(1);

    /// <summary>What switches between a lens with and without perspective, for the menus that offer it.</summary>
    public virtual MenuItem? LensChoice(IView view) => null;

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

/// <summary>Words on a plate beside what a tool does, as how large it is.</summary>
/// <param name="At">The plate's upper left corner in the view, in pixels.</param>
/// <param name="More">Said more quietly behind them.</param>
public readonly record struct ViewPlate(Vector2 At, string Words, string? More = null);

/// <summary>The cells a tool works in, in a flat look: the view's grid shows these in place of its own.</summary>
public readonly record struct ViewCells(Vector2 Origin, Vector2 Size);

/// <summary>A tool in hand: it is told of the pointer before the handles and picking.</summary>
public abstract class ViewTool : IDisposable
{
    /// <summary>What the mouse and the held keys do now, for the line under the view; null for nothing to say. Pairs
    /// of keys and what they do: <c>Drag: move · Ctrl: without snapping</c>.</summary>
    public virtual string? Hint(IView view, Mods held) => null;

    /// <summary>What stands in the bar over the view while it is in hand: the ids of commands, of which those that are ticked
    /// are shown to be on. A line parts one group of commands from the next.</summary>
    public virtual IReadOnlyList<string> Commands => [];

    public virtual ViewPlate? Plate(IView view) => null;
    public virtual ViewCells? Cells(IView view) => null;

    public virtual void Begin(IView view) { }
    public virtual void End(IView view) { }

    /// <returns>Whether it was for the tool: else the handles get it, and then picking.</returns>
    public abstract bool Handle(IView view, in ViewPointer pointer);

    /// <summary>What of the tool is under the pointer while no button is down: what is over the scene is drawn again when it is another than
    /// before. A tool that draws where the pointer is leaves it at that, the place itself; one that lights up what the pointer is on
    /// gives that part.</summary>
    public virtual object? Pointed(in ViewPointer pointer) => pointer.At;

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

    /// <summary>What it says on plates in the corner of the view, over those of the look. It is asked in every frame.</summary>
    IReadOnlyList<ViewNote> Notes(IView view) => [];
}

/// <summary>An overlay with something that can be seized, whatever is picked in the scene, as the keys of a movement. What is dragged it changes by itself, as one step: the scene's own text is not
/// open for it. The handles of what is picked come before it.</summary>
public interface IViewGrips : IViewOverlay
{
    /// <summary>The grip at a point; -1 for none.</summary>
    int GripAt(IView view, Vector2 point);

    /// <summary>A grip was pressed, which may stay a click.</summary>
    void Begin(IView view, int grip, in ViewPointer pointer);
    /// <summary>Moves it. All is worked out from where it began.</summary>
    void Drag(IView view, int grip, in ViewPointer pointer);
    /// <summary>It is let go of.</summary>
    /// <param name="isTakenBack">All is to be as it was before.</param>
    void End(IView view, int grip, bool isTakenBack);

    /// <param name="hot">The grip under the pointer or in hand; -1 for none.</param>
    void Draw(IView view, IViewPen pen, int hot);
    void IViewOverlay.Draw(IView view, IViewPen pen) => Draw(view, pen, hot: -1);
}

/// <summary>On any class of the plugin, or on a card: what a file becomes that is dropped into a view.
/// <code>[DroppedAs("picture", "picture", """{ "Sprite": { "texture": "$asset" } }""", Looks = "fluxion.view2d.2d")]</code></summary>
/// <param name="asset">The kind of asset, as <see cref="AssetEntry.Kind"/>.</param>
/// <param name="json">The new entity's components; <c>$asset</c> stands for the file's UUID.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class DroppedAsAttribute(string id, string asset, string json) : RowAttribute(id)
{
    public string Asset { get; } = asset;
    public string Json { get; } = json;
    public string? Looks { get; set; }
    /// <summary>The endings of the files it is for, with a space between each, where a kind has files of several: <c>.frames</c>.</summary>
    public string? Endings { get; set; }
    /// <summary>It is dropped on a thing that has this component, or one of several with a space between each, as a material on what has a shape: the
    /// thing is given what <see cref="Json"/> has, and no new one is made. Of several rows for one kind of file the first counts that is for the thing.</summary>
    public string? On { get; set; }
    /// <summary>It is given to the one surface that it is dropped on, which <c>$surface</c> stands for: the person has Alt held for that. A list in
    /// <see cref="Json"/> is put to the one that is there, and what is in it for the same thing takes that one's place.</summary>
    public bool OnSurface { get; set; }
}

/// <summary>What a panel hands to be dragged where it becomes a new thing of the scene though no file is one, as a frame cut out of a
/// picture: <c>ui.Drags("frame", () => new ThingDragged(…), "Frame")</c>. A view takes it where it is let go.</summary>
/// <param name="Name">What the thing is called.</param>
/// <param name="Json">The new entity's components, for each look of a view that takes it by its whole id, <c>fluxion.view2d.2d</c>.</param>
public record ThingDragged(string Name, IReadOnlyDictionary<string, string> Json);

/// <summary>Draws over a view's picture, sharp at any size. Colours are the theme's, by their names.</summary>
public interface IViewPen
{
    /// <summary>A line in the world.</summary>
    /// <param name="width">In units of the interface.</param>
    /// <param name="isHidden">It is drawn faintly where something stands before it, else as if nothing did.</param>
    void Line(Vector3 from, Vector3 to, Color colour, float width = 1, bool isHidden = false);
    void Triangle(Vector3 a, Vector3 b, Vector3 c, Color colour);
    /// <summary>A triangle in the view.</summary>
    void Triangle(Vector2 a, Vector2 b, Vector2 c, Color colour);
    /// <summary>A slice of a round area in the view, whose edge from <paramref name="from"/> to <paramref name="to"/> is smooth.</summary>
    void Slice(Vector2 middle, Vector2 from, Vector2 to, Color colour) => Triangle(middle, from, to, colour);
    /// <summary>A line in the view.</summary>
    void Line(Vector2 from, Vector2 to, Color colour, float width = 1);
    void Fill(PixelBox box, Color colour);
    void Outline(PixelBox box, Color colour, float width = 1);
    /// <summary>A part of a picture, below all lines and areas.</summary>
    /// <param name="corners">Where its corners are in the view: the upper left one, and on with the clock.</param>
    /// <param name="part">Its left, top, right and bottom edge in the picture, from 0 to 1; the other way round it is mirrored.</param>
    void Picture(Texture picture, ReadOnlySpan<Vector2> corners, Vector4 part, Color tint) { }
    /// <summary>Things as they stood at another moment, faintly in one colour, below all lines and areas.</summary>
    /// <param name="figure">What the look of this view took.</param>
    /// <param name="colour">In its alpha how strong it is.</param>
    void Figure(IViewFigure figure, Color colour) { }
    /// <summary>A square grip in the view, as large as grips are everywhere.</summary>
    void Grip(Vector2 at, Color colour, bool isHot);
    void Text(Vector2 at, string words, Color colour);
    void Icon(Vector2 at, string icon, Color colour, float size = 16);
    /// <summary>A small plate that says something of what is beside it.</summary>
    /// <param name="at">Its upper left corner.</param>
    /// <param name="more">Said more quietly behind the words.</param>
    /// <param name="colour">Of the icon.</param>
    void Plate(Vector2 at, string icon, string words, string more, Color colour) => Text(at, $"{words} {more}", colour);
    Color Ink(string name);
}

/// <summary>The sizes of a player's screen that a look offers to see the game on.</summary>
public static class ScreenSizes
{
    public static readonly IReadOnlyList<(int Width, int Height)> Usual = [(1280, 720), (1920, 1080), (2560, 1440), (3840, 2160), (1280, 800), (2560, 1080), (1024, 768), (390, 844), (844, 390)];
    public static string Written((int Width, int Height) size) => $"{size.Width} × {size.Height}";

    /// <summary>What <see cref="Written"/> wrote; null for a text that is no size.</summary>
    public static (int Width, int Height)? Read(string text) =>
        text.Split('×', StringSplitOptions.TrimEntries) is [var width, var height] && int.TryParse(width, out var wide) && int.TryParse(height, out var high) && wide > 0 && high > 0 ? (wide, high) : null;
}
