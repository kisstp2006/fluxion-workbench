// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Workbench;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>The camera of a scene that a look is seen through for as long as somebody wants it, wherever that camera goes: a certain one, or the one that the game is seen through,
/// whichever that is. A look has one of its own, and asks it before each picture.
/// <code>
/// private readonly ChosenCamera&lt;Camera3D&gt; _through = new(shell);
/// public override Guid? SeenThrough(IView view) => _through.In(view, this);
/// </code></summary>
/// <typeparam name="TCamera">The component that makes a thing a camera of the look.</typeparam>
public sealed class ChosenCamera<TCamera>(Shell shell) where TCamera : unmanaged
{
    private const string Id = "through", Said = "fluxion.view.through.";
    /// <summary>What stands before it in what <see cref="Written"/> gives, and the camera of the game there.</summary>
    private const char Sign = '@';
    private const string OfGame = "game";

    private Guid? _camera;
    private bool _isOfGame;

    /// <summary>The camera, while the scene has it: one that is taken out and brought back is seen through again.</summary>
    public Guid? In(IView view, ViewLook look) => _isOfGame ? look.GameCamera(view) : _camera is { } camera && Has(view, camera) ? camera : null;

    /// <summary>Whether a thing is a camera of the look.</summary>
    public static bool Has(IView view, Guid thing) => view.Scene.InWorld(thing) is { IsAlive: true } there && there.Has<TCamera>();

    /// <summary>Chooses one, or none.</summary>
    /// <returns>False where the thing is no camera of the look.</returns>
    public bool Choose(IView view, Guid? camera)
    {
        if (camera is { } thing && !Has(view, thing)) return false;
        (_camera, _isOfGame) = (camera, false);
        return true;
    }

    /// <summary>Chooses the one that the game is seen through, whichever that is from picture to picture: with a film that is another with each cut.</summary>
    public void ChooseGame() => (_camera, _isOfGame) = (null, true);

    /// <summary>All cameras of the scene, also those inside its instances, by their names.</summary>
    private static IEnumerable<(Guid Camera, string Name)> CamerasOf(IView view)
    {
        List<(Guid, string)> cameras = [];
        foreach (var chunk in view.Scene.World.Entities.Query<TCamera>())
            foreach (var entity in chunk.Entities)
                if (view.Scene.Of(entity) is { } known) cameras.Add((known, view.Scene.NameOf(known) ?? ""));
        return cameras.OrderBy(static camera => camera.Item2, StringComparer.CurrentCultureIgnoreCase);
    }

    /// <summary>What it is chosen from, for the bar over the view.</summary>
    /// <param name="let">Done before it is let go of, for a look whose own camera is to go on from there.</param>
    public ViewChoice Choice(IView view, ViewLook look, Action? let = null)
    {
        var now = In(view, look);
        void Take(Guid? camera, bool isOfGame)
        {
            if (camera is null && !isOfGame) let?.Invoke();
            (_camera, _isOfGame) = (camera, isOfGame);
            view.Redraw();
        }
        return new(Id, Icons.Camera, now is { } through ? view.Scene.NameOf(through) ?? "" : "", shell.Words[Said + "tip"],
        [
            new(shell.Words[Said + "free"], () => Take(null, false)) { Ticked = now is null },
            new(shell.Words[Said + "game"], () => Take(null, true)) { Ticked = _isOfGame, Enabled = look.GameCamera(view) is not null },
            .. CamerasOf(view).Select((camera, index) => new MenuItem(camera.Name, () => Take(camera.Camera, false)) { Icon = Icons.Camera, Ticked = !_isOfGame && camera.Camera == now, StartsGroup = index == 0 }),
        ]);
    }

    /// <summary>What is said over the view while it is seen through one.</summary>
    public ViewNote? Note(IView view, ViewLook look) => In(view, look) is not { } camera ? null
        : new(Icons.Camera, shell.Words.Say(Said + "note", ("camera", view.Scene.NameOf(camera) ?? "")), Ink: "accent", Keys: shell.Keys.Map.Shown("fluxion.view.through"));

    /// <summary>Put behind what a look writes down of its own camera; nothing where none is chosen.</summary>
    public string Written => _isOfGame ? $" {Sign}{OfGame}" : _camera is { } camera ? $" {Sign}{camera}" : "";

    /// <summary>Takes what <see cref="Written"/> gave out of what a look wrote down.</summary>
    /// <returns>What the look itself wrote.</returns>
    public string Read(string written)
    {
        if (written.IndexOf(Sign) is not (>= 0 and var at)) return written;
        var chosen = written[(at + 1)..];
        (_isOfGame, _camera) = (chosen == OfGame, Guid.TryParse(chosen, out var camera) ? camera : null);
        return written[..at].TrimEnd();
    }
}

/// <summary>The part of a view that the player sees, while it is seen through a camera of the scene.</summary>
public static class PlayersPart
{
    private const float Around = 0.6f, Edge = 0.55f;

    /// <summary>Where all of the player's screen is in a view, as large as it can be there and in its middle.</summary>
    public static PixelBox Of(IView view, (int Width, int Height) screen)
    {
        var scale = Math.Min((float)view.Width / screen.Width, (float)view.Height / screen.Height);
        var (width, height) = ((int)MathF.Round(screen.Width * scale), (int)MathF.Round(screen.Height * scale));
        return new((view.Width - width) / 2, (view.Height - height) / 2, width, height);
    }

    /// <summary>Darkens what the player does not see.</summary>
    public static void Draw(IView view, IViewPen pen, PixelBox part)
    {
        var dark = new Color(0, 0, 0, Around);
        // The view is either wider than the player's screen or higher.
        if (part.X > 0)
        {
            pen.Fill(new(0, 0, part.X, view.Height), dark);
            pen.Fill(new(part.Right, 0, view.Width - part.Right, view.Height), dark);
        }
        if (part.Y > 0)
        {
            pen.Fill(new(0, 0, view.Width, part.Y), dark);
            pen.Fill(new(0, part.Bottom, view.Width, view.Height - part.Bottom), dark);
        }
        pen.Outline(part, pen.Ink("text") with { A = Edge });
    }
}
