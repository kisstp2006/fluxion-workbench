// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

/// <summary>What commands and menus do to the curves.</summary>
public sealed partial class CurveView
{
    /// <summary>The picked keys of each curve that can be changed.</summary>
    private IEnumerable<(ValueCurve Curve, int[] Keys)> Changeable =>
        _picked.Curves.Select(id => (Curve: CurveBefore(id)!, Keys: _picked.Of(id))).Where(static each => !each.Curve.ReadOnly);

    /// <summary>Whether anything is picked that can be changed.</summary>
    public bool CanChange => Changeable.Any();

    public void Delete() => Do([.. Changeable.SelectMany(static each => each.Keys.Select(key => new CurveChange.Remove(each.Curve.Id, key)))]);

    /// <summary>Has the curve turn in a way at the picked keys.</summary>
    public void Turn(CurveSides sides, CurveTurn turn) => Do([.. Changeable.SelectMany(each => each.Curve.Turn(each.Keys, sides, turn, host.Ways))]);

    /// <summary>Has the curve come to the picked keys, or go on from them, by a way that has a name.</summary>
    /// <param name="way">Its id; none for straight on.</param>
    public void Go(CurveSides sides, string? way) => Do([.. Changeable.SelectMany(each => each.Curve.Go(each.Keys, sides, way))]);

    /// <summary>How the curve comes to the picked keys or leaves them; none where they are not alike.</summary>
    /// <param name="side">One of the two.</param>
    public CurveTurn? TurnOf(CurveSides side)
    {
        CurveTurn? found = null;
        // To ask for the ways again at each of a thousand keys takes longer than all else.
        var ways = host.Ways;
        foreach (var pick in PickedNow)
        {
            if (Find(pick.Curve) is not { } curve || curve.TurnOf(pick.Key, side, ways) is not { } turn) continue;
            if (found is { } before && before != turn) return null;
            found = turn;
        }
        return found;
    }

    /// <summary><see cref="TurnOf"/> in words, for a field that opens <see cref="TurnMenu"/>: the way's own title where it goes by one.</summary>
    public string TurnWords(CurveSides side)
    {
        if (TurnOf(side) is not { } turn) return PanelUi.MixedMark;
        if (turn != CurveTurn.Way) return Say(WordOf(turn));
        var titles = PickedNow.Select(pick => WayOf(pick, side)?.Title).Where(static title => title is not null).Distinct().Take(2).ToArray();
        return titles.Length == 1 ? titles[0]! : PanelUi.MixedMark;
    }

    private CurveWay? WayOf(CurvePick pick, CurveSides side)
    {
        if (Find(pick.Curve) is not { } curve || curve.TurnOf(pick.Key, side, host.Ways) != CurveTurn.Way) return null;
        return host.Ways.Find(curve.Keys[side == CurveSides.In ? pick.Key : pick.Key + 1].Way!);
    }

    private static string WordOf(CurveTurn turn) => turn switch { CurveTurn.Smooth => "smooth", CurveTurn.Free => "free", CurveTurn.Steps => "steps", _ => "straight" };

    /// <summary>A key on the picked curves at a time, or on all where none is picked. The curve goes on as it is. Where a key is there already it is picked.</summary>
    public void AddAt(double seconds)
    {
        Follow();
        var at = (float)Math.Clamp(seconds, host.Times.First, host.Times.Last);
        var on = _curves.Where(curve => _picked.Count == 0 || _picked.Of(curve.Id).Length > 0).Where(static curve => !curve.ReadOnly).ToArray();
        var there = on.Select(curve => new CurvePick(curve.Id, KeyAt(curve, at))).Where(static pick => pick.Key >= 0).ToArray();
        if (there.Length == on.Length) Pick(there);
        else Do([.. on.Where(curve => KeyAt(curve, at) < 0).SelectMany(curve => curve.Added(at, host.Ways))]);
    }

    /// <summary>Moves the picked keys by frames, and by a tenth of what is between two lines of values.</summary>
    /// <param name="way">One to the right or up.</param>
    public void Nudge(Vector2 way)
    {
        const double OfStep = 0.1, WithoutFrames = 0.01;
        if (_picked.Count > 0) Do(MovedBy(way.X * (host.Rate > 0 ? 1 / host.Rate : WithoutFrames), way.Y * ValueStep * OfStep));
    }

    /// <summary>Brings the picked keys in sight, or all.</summary>
    public void Frame(bool all)
    {
        _wantsFrame = (!all && _picked.Count > 0, true);
        shell.Redraw();
    }

    // ---- Menus

    /// <summary>The ways to turn at the picked keys, for a menu or for a field that shows <see cref="TurnWords"/>.</summary>
    public IReadOnlyList<MenuItem> TurnMenu(CurveSides sides)
    {
        var (comes, goes) = (sides == CurveSides.Out ? null : TurnOf(CurveSides.In), sides == CurveSides.In ? null : TurnOf(CurveSides.Out));
        var now = comes is null || goes is null || comes == goes ? comes ?? goes : null;
        var ways = PickedNow.Select(pick => WayOf(pick, sides == CurveSides.Out ? CurveSides.Out : CurveSides.In)).Distinct().Take(2).ToArray();
        var way = now == CurveTurn.Way && ways.Length == 1 ? ways[0] : null;
        MenuItem Item(CurveTurn turn, string? icon = null) => new(Say(WordOf(turn)), () => Turn(sides, turn)) { Ticked = now == turn, Icon = icon };
        MenuItem OfWay(CurveWay each) => new(each.Title, () => Go(sides, each.Id)) { Ticked = each == way };
        List<MenuItem> items = [Item(CurveTurn.Smooth, Icons.Curve), Item(CurveTurn.Free), Item(CurveTurn.Straight), Item(CurveTurn.Steps)];
        var usual = items.Count;
        foreach (var group in host.Ways.GroupBy(static each => each.Group))
        {
            MenuItem[] entries = [.. group.Select(OfWay)];
            var isFirst = items.Count == usual;
            if (group.Key.Length > 0) items.Add(new(group.Key, null) { Entries = entries, StartsGroup = isFirst });
            else items.AddRange(entries.Select((entry, place) => entry with { StartsGroup = isFirst && place == 0 }));
        }
        return items;
    }

    private IReadOnlyList<MenuItem> MenuAt(in Pointed on)
    {
        if (on.Part is CurvePart.Key or CurvePart.Handle)
        {
            var enabled = CanChange;
            return
            [
                new(Say("comes"), null) { Entries = TurnMenu(CurveSides.In), Enabled = enabled },
                new(Say("goes"), null) { Entries = TurnMenu(CurveSides.Out), Enabled = enabled },
                .. TurnMenu(CurveSides.Both).Select((item, place) => item with { StartsGroup = item.StartsGroup || place == 0, Enabled = enabled }),
                new(Say("delete"), Delete) { Icon = Icons.Trash, IsDanger = true, Enabled = enabled, StartsGroup = true },
                .. Below(shell.MenuOf(KeyMenu)),
            ];
        }
        var seconds = Whole(time.At(_pointer.X));
        return [new(Say("add"), () => AddAt(seconds)) { Icon = Icons.Plus, Enabled = _curves.Any(static curve => !curve.ReadOnly) }, new(Say("show-all"), () => Frame(all: true)) { StartsGroup = true }, .. Below(shell.MenuOf(GroundMenu))];

        static IEnumerable<MenuItem> Below(IReadOnlyList<MenuItem> items) => items.Select(static (item, place) => item with { StartsGroup = item.StartsGroup || place == 0 });
    }
}
