// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Platform;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench;

/// <summary>A tab of the window. Its class has a <see cref="PanelAttribute"/>; an object of it is made when its tab is first
/// seen, and let go of when the tab is closed or its plugin goes.
/// <code>
/// [Panel("notes", Title = "Notes", Icon = "text")]
/// public sealed class NotesPanel : Panel { public override void Draw(PanelUi ui) => ui.Text("…"); }
/// </code></summary>
public abstract class Panel : IDisposable
{
    public DockTab Tab { get; internal set; } = null!;
    public Shell Shell { get; internal set; } = null!;

    /// <summary>What its tab says; the title of its row where it is null.</summary>
    public virtual string? Title => null;
    /// <summary>The icon in its tab; that of its row where it is null.</summary>
    public virtual string? Icon => null;
    /// <summary>Something in it is not saved: a dot stands in its tab.</summary>
    public virtual bool IsChanged => false;
    /// <summary>How far what it shows is with being opened, from 0 to 1: a small bar in its tab shows it. Null when all is there.</summary>
    public virtual float? Progress => null;
    /// <summary>What stands in its tab's own menu beside closing it, as what else it can show.</summary>
    public virtual IReadOnlyList<MenuItem> TabEntries => [];
    /// <summary>Where its keys are looked up now, the nearest first; the place its row names where it is empty.</summary>
    public virtual IReadOnlyList<string> KeyPlaces => [];

    /// <summary>Draws it. This happens only when something may have changed: while nothing does, nothing is drawn.</summary>
    public abstract void Draw(PanelUi ui);

    /// <summary>Draws only a picture in it that has a texture of its own, once the time that <see cref="WakePicture"/> was given is over: the
    /// window around it is shown as it was, which is quicker by far than to lay it out.</summary>
    public virtual void DrawPicture() => Redraw();

    /// <summary>Has <see cref="DrawPicture"/> called after so many seconds, for a picture that goes on by itself while nothing beside it changes. It
    /// is for once, and for as long as the window is not laid out anew.</summary>
    protected void WakePicture(double seconds) => Shell.WakePicture(this, seconds);

    /// <summary>Has what it draws by itself drawn anew, with the window about it as it was laid out: called from <see cref="DrawPicture"/>, as for a playhead that
    /// goes on. All that is laid out, as fields and words of the interface, stays as it is.</summary>
    protected void DrawOwnAgain() => Shell.DrawOwnAgain(this);

    /// <summary>Told of the pointer and the keys before the buttons and fields in it, as a view needs it. While the button is
    /// held that went down in it, the pointer's ways are told here wherever it is. Where a move of the pointer changes what is
    /// drawn, <see cref="Redraw"/> has it drawn; what is under it, and what asks <see cref="PanelUi.Pointer"/>, is seen to already.</summary>
    /// <returns>Whether that was all it was for.</returns>
    public virtual bool Handle(in PanelInput input) => false;

    /// <summary>What is picked in it, as the handbook has its pages, the nearest first: <c>component/Sprite</c>. The handbook's key opens the first that it has.</summary>
    public virtual IReadOnlyList<string> Subjects => [];

    /// <summary>Goes to something in it that another part of the window speaks of, by its id. One that does not know it stays as it is.</summary>
    public virtual void Seek(string what) { }

    /// <summary>What it needs to be as it was, kept with the layout; <see cref="DockTab.State"/> has it when it is made anew.</summary>
    public virtual string? Save() => null;

    /// <summary>What the pointer and keys do in it now, for the line at the window's foot: <c>("Drag", "move")</c>.</summary>
    public virtual IReadOnlyList<(string Keys, string Does)> Hints => [];

    /// <summary>Asked before its tab is closed; false keeps it, as while it asks about unsaved work.</summary>
    public virtual bool MayClose() => true;

    /// <summary>Has the window drawn again, from any thread.</summary>
    public void Redraw() => Shell.Redraw();

    public virtual void Dispose() { }
}

public enum PanelInputKind { Moved, Pressed, Released, Wheel, Key, KeyUp, Typed }

/// <summary>Something the pointer or the keys did.</summary>
/// <param name="Pointer">Where the pointer is in the window, in units, as <see cref="PanelUi.BoxOf(string)"/> counts.</param>
/// <param name="Wheel">The notches to the right and up.</param>
/// <param name="Letter">What was typed.</param>
public readonly record struct PanelInput(PanelInputKind Kind, Vector2 Pointer, Mods Held, MouseButton Button = default, Key Key = Key.Unknown, Vector2 Wheel = default, string Letter = "", bool IsDouble = false, bool Repeats = false);
