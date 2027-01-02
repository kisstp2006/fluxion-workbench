// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;
using Fluxion.Plugins.Kernel;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Commands;
using Event = Fluxion.Platform.Event;

namespace Fluxion.Workbench;

/// <summary>Is given the mouse and the keys in place of the window, for as long as another program is worked in within a panel, as a game that is
/// played there. See <see cref="Shell.GiveInput"/>.</summary>
public interface IInputTaker
{
    /// <summary>Told of keys, letters, the mouse and fingers as the window hears of them, with places in the window's pixels. The keys of commands
    /// that the window keeps (<see cref="CommandAttribute.IsKept"/>) are not among them.</summary>
    /// <returns>Whether it was for it. A press that was not is the window's, which has everything back with it.</returns>
    bool Take(in Event happened);

    /// <summary>How the pointer is now: gone altogether while the other program has it locked, and then only the ways it goes are told. The window has
    /// it so with its next frame, and at once where that is asked for (<see cref="Shell.Redraw"/>).</summary>
    CursorMode Pointer { get; }

    /// <summary>What the other program shows in the place of the arrow; null for one of the system's shapes.</summary>
    PixelImage? PointerPicture => null;

    /// <summary>Where the caret stands in the window, in pixels, while words are typed in the other program; null while none are.</summary>
    Box? Typing { get; }

    /// <summary>The window has all of it again: what is still held down comes up elsewhere.</summary>
    void LetGo();
}

/// <summary>The mouse and the keys while they are for another program that is worked in within a panel.</summary>
public sealed partial class Shell
{
    private IInputTaker? _taker;
    private Panel? _takersPanel;
    private PixelImage? _pointerPicture;

    /// <summary>Whether the person works in this program, and not in another one's window.</summary>
    public bool IsInFront => _window is not { } window || window.IsFocused;

    /// <summary>Whether something is typed or held with the mouse in the window, which is not to be taken from the person.</summary>
    public bool IsWorkedIn => _ui.IsEditing;

    /// <summary>The game controllers as they are now, each in its slot, for whoever hears the keys as a game does. Nothing wakes the window as one is moved: who wants to know looks
    /// again after a while (<see cref="Interface.PanelUi.Wake"/>).</summary>
    public ReadOnlySpan<Gamepad> Controllers => _platform is { } platform ? platform.Gamepads : _options.Controllers?.Invoke() ?? [];

    /// <summary>Whether another has the mouse and the keys now.</summary>
    public bool IsInputGiven => _taker is not null;

    /// <summary>Gives the mouse and the keys to another for as long as a panel is in front: until the person presses elsewhere or goes to another
    /// program, the window asks something, or <see cref="TakeInputBack"/>.</summary>
    /// <param name="panel">The one that the other program is seen in, which comes to the front.</param>
    public void GiveInput(Panel panel, IInputTaker taker)
    {
        if (_taker == taker) return;
        TakeInputBack();
        EndTyping();
        if (PanelAtFront != panel)
        {
            MakeSeen(panel.Tab);
            Layout.Activate(panel.Tab);
        }
        _focused = panel;
        // What is held down now comes up with the other one.
        LetGo();
        (_taker, _takersPanel) = (taker, panel);
        Redraw();
    }

    /// <summary>The mouse and the keys are the window's again.</summary>
    public void TakeInputBack()
    {
        if (_taker is not { } taker) return;
        (_taker, _takersPanel) = (null, null);
        if (_window is { } window) UsePointerOf(null, window);
        PluginCalls.Do(taker, "letting go of the mouse and the keys", taker.LetGo);
        Redraw();
    }

    /// <summary>Something of the window itself wants an answer, or its panel is not in front any more.</summary>
    private void TakeBackIfNeeded()
    {
        if (_taker is not null && (PanelAtFront != _takersPanel || _dialog is not null || _quick is not null || _ui.IsMenuOpen || _ui.IsPopupOpen)) TakeInputBack();
    }

    /// <returns>Whether that was all it was for.</returns>
    private bool GivesAway(in Event happened)
    {
        TakeBackIfNeeded();
        if (_taker is not { } taker) return false;
        var isFree = taker.Pointer is CursorMode.Normal or CursorMode.Hidden;
        var isPress = happened.Kind == EventKind.MouseButton && happened.Button.Action != KeyAction.Release;
        if (isPress && isFree) PointerMoved((float)happened.Button.X, (float)happened.Button.Y);
        switch (happened.Kind)
        {
            case EventKind.Focus when !happened.State.Value:
                TakeInputBack();
                return false;
            case EventKind.Key when happened.Key.Action != KeyAction.Release && IsKept(new(happened.Key.Key, happened.Key.Mods)):
                return false;
            // Something of the window stands over the panel there, as a notice.
            case EventKind.MouseButton when isPress && isFree && PanelAtPointer() != _takersPanel:
                TakeInputBack();
                return false;
            case EventKind.Key or EventKind.Char or EventKind.MouseButton or EventKind.Cursor or EventKind.Scroll or EventKind.Touch:
                break;
            default: return false;
        }
        var told = happened;
        var isTaken = false;
        if (!PluginCalls.Do(taker, "taking the mouse and the keys", () => isTaken = taker.Take(told))) TakeInputBack();
        else if (isPress && !isTaken) TakeInputBack();
        // The window goes on showing what a free pointer is over.
        return isTaken && !(isFree && happened.Kind == EventKind.Cursor);
    }

    private void UsePointerOf(IInputTaker? taker, Window window)
    {
        var mode = taker?.Pointer ?? CursorMode.Normal;
        if (window.CursorMode != mode) window.CursorMode = mode;
        var picture = taker?.PointerPicture;
        if (ReferenceEquals(picture?.Pixels, _pointerPicture?.Pixels)) return;
        _pointerPicture = picture;
        window.SetCursorImage(picture);
    }

    private bool IsKept(Chord chord) => Keys.Map.Find(chord, [.. KeyPlaces()]) is { } id && Commands.Find(id)?.IsKept == true;
}
