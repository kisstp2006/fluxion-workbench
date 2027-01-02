// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench;

/// <summary>Shows a person where something of the window is, with a ring round it.</summary>
public sealed partial class Shell
{
    private const int RingAway = 3, RingWidth = 2, HaloWidth = 4;
    private const float HaloStrength = 0.25f;

    private string? _pointedAt;
    /// <summary>Where the ring was in the last frame: what moves is laid out before it.</summary>
    private Box _ringAt;

    /// <summary>What a ring is round, by the id that <see cref="PanelUi.IsOf(string, string, string)"/> was told: that of a row, or of a thing in its panel,
    /// <c>fluxion.files.files#Assets/Balloon.png</c>. Nothing is pointed at while it is null, or while it is not to be seen.</summary>
    public string? PointedAt
    {
        get => _pointedAt;
        set
        {
            if (_pointedAt == value) return;
            _pointedAt = value;
            Redraw();
        }
    }

    /// <summary>Whether what is pointed at was drawn in the last frame.</summary>
    public bool IsPointedAtSeen => _pointedAt is { } what && SeenBoxOf(_ui, what) is not null;

    /// <summary>What is under the pointer: the id of its row, or of a thing in its panel, and what a person calls it.</summary>
    public (string Id, string Title)? UnderPointer => _ui.OwnerAtPointer;

    /// <summary>What the person works with now, as the handbook has its pages, the nearest first: see <see cref="Panel.Subjects"/>.</summary>
    public IReadOnlyList<string> SubjectsNow
    {
        get
        {
            if (PanelAtFront is not { } front) return [];
            IReadOnlyList<string> own = [];
            Guarded(front, panel => (own = panel.Subjects).Count > 0);
            return [.. own, "panel/" + front.Tab.Panel];
        }
    }

    /// <summary>What of it is inside the panel it is drawn in; null where that is nothing, as when it is scrolled away.</summary>
    private static Box? SeenBoxOf(PanelUi ui, string what)
    {
        if (ui.BoxOfOwner(what) is not var (box, tab)) return null;
        if (tab is null || ui.BoxOf(BodyId(tab)) is not { } body) return box;
        var (left, top) = (MathF.Max(box.X, body.X), MathF.Max(box.Y, body.Y));
        var (right, bottom) = (MathF.Min(box.X + box.Width, body.X + body.Width), MathF.Min(box.Y + box.Height, body.Y + body.Height));
        return right > left && bottom > top ? new Box { X = left, Y = top, Width = right - left, Height = bottom - top } : null;
    }

    private unsafe void DrawRing(PanelUi ui)
    {
        if (_pointedAt is not { } what || SeenBoxOf(ui, what) is not { } box) return;
        if (!box.Equals(_ringAt)) ui.Wake(0);
        _ringAt = box;
        // The halo is round the ring, so that it is seen on any ground.
        Around(box, RingAway + HaloWidth, HaloWidth, ui.Shades.Accent.WithAlpha(HaloStrength));
        Around(box, RingAway, RingWidth, ui.Shades.Accent);

        void Around(in Box box, int away, int width, Fluxion.Core.Graphics.Color color)
        {
            var place = new Floating { Attach = Attach.Root, Offset = new Vector2(box.X - away, box.Y - away), ZIndex = Layer.Drop };
            ui.Raw.Empty(new Declaration
            {
                Floating = &place, Width = Sizing.Fixed(box.Width + 2 * away), Height = Sizing.Fixed(box.Height + 2 * away), Passthrough = true, CornerRadius = Corners.All(ui.Shades.Round + away),
                Border = new Border { Color = PanelUi.Of(color), Width = Padding.All((ushort)width) },
            });
        }
    }
}
