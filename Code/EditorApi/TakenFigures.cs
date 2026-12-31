// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;

namespace Fluxion.Editor.Api;

/// <summary>Things as they stood when a look took them: see <see cref="ViewLook.TakeFigure"/>. The look lets go of it by itself once a picture was drawn without it.</summary>
public interface IViewFigure
{
    /// <summary>Whether it can be drawn as the view is now. Else it is to be taken anew, as in a flat look whose camera moved.</summary>
    bool Fits(IView view);
}

/// <summary>The figures that a look has taken and that are still drawn.</summary>
/// <typeparam name="TFigure">What it draws them by.</typeparam>
public sealed class TakenFigures<TFigure> : IDisposable where TFigure : class, IDisposable
{
    private sealed class Taken(TakenFigures<TFigure> of, TFigure figure, Func<IView, bool>? fits) : IViewFigure
    {
        public TFigure Figure { get; } = figure;
        public bool Fits(IView view) => of._all.Contains(this) && fits?.Invoke(view) != false;
    }

    private readonly HashSet<Taken> _all = [];
    private readonly HashSet<Taken> _drawn = [];
    private readonly List<(TFigure Figure, Vector4 Colour)> _figures = [];

    /// <param name="fits">Whether it can still be drawn, for a look where that is not always so.</param>
    public IViewFigure Add(TFigure figure, Func<IView, bool>? fits = null)
    {
        var taken = new Taken(this, figure, fits);
        _all.Add(taken);
        return taken;
    }

    /// <summary>What is to be drawn now, in the order it is given. All others are let go of.</summary>
    public ReadOnlySpan<(TFigure Figure, Vector4 Colour)> Draw(IReadOnlyList<(IViewFigure Figure, Color Colour)> figures)
    {
        ArgumentNullException.ThrowIfNull(figures);
        _figures.Clear();
        if (_all.Count == 0) return [];
        _drawn.Clear();
        foreach (var (figure, colour) in figures)
            if (figure is Taken taken && _all.Contains(taken))
            {
                _drawn.Add(taken);
                _figures.Add((taken.Figure, new(colour.R, colour.G, colour.B, colour.A)));
            }
        foreach (var taken in _all)
            if (!_drawn.Contains(taken)) LetGo(taken);
        return CollectionsMarshal.AsSpan(_figures);
    }

    private void LetGo(Taken taken)
    {
        _all.Remove(taken);
        taken.Figure.Dispose();
    }

    public void Dispose()
    {
        foreach (var taken in _all) LetGo(taken);
    }
}
