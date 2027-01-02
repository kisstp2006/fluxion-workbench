// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;

namespace Fluxion.Editor.Api;

/// <summary>On any class of the plugin, or on a card: pages of the handbook that are written by hand, one chapter of it. Its name is the row's title.
/// <code>[HandbookPages("guide", "pages", Title = "Dialogue", Order = 60)]</code></summary>
/// <param name="folder">A folder beside the card with one in it for each language, <c>pages/en</c>, whose files are Markdown. A number before a name only says its place: <c>10-beginnings.md</c> is
/// the page <c>acme.dialogue.guide/beginnings</c>. Where a language has not got a page, the English one is shown.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class HandbookPagesAttribute(string id, string folder) : RowAttribute(id)
{
    public string Folder { get; } = folder;
}

/// <summary>On an <see cref="IHandbookSource"/>: pages of the handbook that are made of what the editor knows, one chapter of it. Its name is the row's title.
/// <code>[HandbookSource("nodes", Order = 40)] public sealed class NodePages(…) : IHandbookSource { … }</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class HandbookSourceAttribute(string id) : RowAttribute(id);

/// <summary>A page of the handbook.</summary>
/// <param name="Address">What a link leads to it by, and the handbook's key: <c>component/Sprite</c>.</param>
/// <param name="Text">Gives its Markdown in the language of the window. It is asked for when the page is shown or searched.</param>
public sealed record HandbookPage(string Address, string Title, Func<string> Text)
{
    /// <summary>What it stands with in its chapter; nothing where the chapter has no parts.</summary>
    public string? Section { get; init; }
    public string? Icon { get; init; }
    /// <summary>Where the pictures are that it names; null where it has none.</summary>
    public string? Folder { get; init; }
    /// <summary>Addresses that lead to a heading of it, <c>node/material/mix</c> to the anchor <c>mix</c>, for what has no page of its own.</summary>
    public IReadOnlyDictionary<string, string> Holds { get; init; } = new Dictionary<string, string>();
}

/// <summary>Makes pages of the handbook.</summary>
public interface IHandbookSource
{
    /// <summary>All there are now, in their order. It is asked on the window's thread, and again once <see cref="Changed"/> was raised.</summary>
    IReadOnlyList<HandbookPage> Pages { get; }

    event Action? Changed;
}

/// <summary>The handbook. Nobody gives it where its plugin is off.</summary>
public interface IHandbook
{
    /// <summary>Whether there is a page at an address, or a heading of one.</summary>
    bool Has(string address);

    /// <summary>Opens it at a page; at its beginning where there is none at that address.</summary>
    void Show(string? address = null);
}
