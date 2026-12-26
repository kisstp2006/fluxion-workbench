// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.SceneText;

namespace Fluxion.Editor.Api;

/// <summary>The marks of a view: an icon for each thing that has a place and nothing to be seen, as a lamp or a camera. An instance
/// is one thing: it has a mark where nothing in it is seen, and then that of the first of its parts that says what it is.
/// <code>
/// private readonly PlaceMarks _marks = new(looks.MarkOf, thing => picker.BoundsOf(thing) is not null);
/// foreach (var (thing, entity, icon) in _marks.In(view.Scene)) …
/// </code></summary>
/// <param name="iconOf">The icon by the text of a thing; null for one that needs no mark.</param>
/// <param name="isSeen">Whether an entity is drawn by itself. It may be so later, when its shape was read.</param>
public sealed class PlaceMarks(Func<SceneEntity, string?> iconOf, Func<Entity, bool> isSeen) : IDisposable
{
    /// <summary>Whether one that has a mark is seen by now is asked in every so many pictures only, for a few of them each time.</summary>
    private const int AskedAgainEvery = 30;

    /// <summary>What is known of a thing that may have a mark.</summary>
    private sealed class Mark
    {
        /// <summary>Null for an instance, until it is known that it needs one.</summary>
        public string? Icon;
        public bool WasAsked;
    }

    private readonly KeptThings<Mark> _marked = new(text => text.Instance is not null ? new() : iconOf(text) is { } icon ? new() { Icon = icon } : null);
    private int _picture;

    /// <summary>All that are marked now. A thing that is seen after all is not asked about again before it is changed.</summary>
    public IEnumerable<(Guid Thing, Entity Entity, string Icon)> In(ISceneDocument scene)
    {
        // Of a thousand instances of a file, one is looked through.
        Dictionary<string, string?>? ofFiles = null;
        var turn = _picture++;
        foreach (var (thing, mark) in _marked.In(scene))
        {
            if (scene.InWorld(thing) is not { IsActive: true } entity) continue;
            if (!mark.WasAsked || turn++ % AskedAgainEvery == 0)
            {
                mark.WasAsked = true;
                var file = scene.File.Find(thing)?.Instance;
                if (file is null ? isSeen(entity) : IsAnySeen(entity)) mark.Icon = null;
                else if (mark.Icon is null)
                {
                    ofFiles ??= [];
                    if (!ofFiles.TryGetValue(file!, out var inside)) ofFiles[file!] = inside = IconIn(scene, entity);
                    mark.Icon = inside;
                }
                if (mark.Icon is null) _marked.Leave(scene, thing);
            }
            if (mark.Icon is { } icon) yield return (thing, entity, icon);
        }
    }

    public bool Has(ISceneDocument scene, Guid thing) =>
        _marked.In(scene).TryGetValue(thing, out var mark) && scene.InWorld(thing) is { IsActive: true } entity
        && (mark.Icon is not null || !IsAnySeen(entity) && IconIn(scene, entity) is not null);

    private bool IsAnySeen(Entity entity)
    {
        if (isSeen(entity)) return true;
        foreach (var child in entity.Children)
            if (IsAnySeen(child)) return true;
        return false;
    }

    private string? IconIn(ISceneDocument scene, Entity entity)
    {
        if (scene.Of(entity.Id) is { } thing && scene.TextOf(thing) is { } text && iconOf(text) is { } icon) return icon;
        foreach (var child in entity.Children)
            if (IconIn(scene, child) is { } inside) return inside;
        return null;
    }

    public void Dispose() => _marked.Dispose();
}
