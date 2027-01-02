// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>A socket of a node as the handbook tells of it.</summary>
public readonly record struct SocketText(string Title, string? About);

/// <summary>A node of a graph as the handbook tells of it.</summary>
/// <param name="Id">What its page's address ends with.</param>
/// <param name="Group">Its group, whose page it is on: in the page's address, in any language the same.</param>
/// <param name="GroupTitle">What the group is called in the language of the window.</param>
/// <param name="Sockets">Gives its inputs and its outputs. It is asked for when the page is shown.</param>
public sealed record NodeText(string Id, string Group, string GroupTitle, string Title, string? Help, Func<(IReadOnlyList<SocketText> Inputs, IReadOnlyList<SocketText> Outputs)> Sockets);

/// <summary>Pages of the handbook for the nodes of a kind of graphs: one for each group, with a heading for each node, to which the node's own address leads.
/// <code>public IReadOnlyList&lt;HandbookPage> Pages => NodePages.Of("node/material/", nodes, shell.Words);</code></summary>
public static class NodePages
{
    /// <param name="way">What the addresses begin with.</param>
    public static IReadOnlyList<HandbookPage> Of(string way, IEnumerable<NodeText> nodes, Words words) => [.. nodes.GroupBy(static node => node.Group).Select(group =>
    {
        NodeText[] all = [.. group.DistinctBy(static node => node.Id)];
        return new HandbookPage($"{way}group/{NameOf(group.Key)}", all[0].GroupTitle, () => TextOf(all[0].GroupTitle, all, words)) { Holds = all.ToDictionary(node => way + node.Id, static node => node.Id) };
    })];

    /// <summary>"Color & Light" as it stands in an address: <c>color-light</c>.</summary>
    private static string NameOf(string group) => string.Join('-', string.Concat(group.Select(static letter => char.IsLetterOrDigit(letter) ? char.ToLowerInvariant(letter) : ' ')).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static string TextOf(string title, IReadOnlyList<NodeText> nodes, Words words)
    {
        var page = new StringBuilder("# ").AppendLine(MarkdownText.Escaped(title)).AppendLine();
        foreach (var node in nodes)
        {
            page.Append("## ").Append(MarkdownText.Escaped(node.Title)).Append(" {#").Append(node.Id).AppendLine("}").AppendLine();
            if (node.Help is { Length: > 0 } help) page.AppendLine(MarkdownText.Escaped(help)).AppendLine();
            var (inputs, outputs) = node.Sockets();
            Write(page, words["handbook.inputs"], words["handbook.input"], inputs, words);
            Write(page, words["handbook.outputs"], words["handbook.output"], outputs, words);
        }
        return page.ToString();
    }

    /// <summary>A table where something is said of a socket, and one line where their names say it all.</summary>
    private static void Write(StringBuilder page, string all, string one, IReadOnlyList<SocketText> sockets, Words words)
    {
        if (sockets.Count == 0) return;
        if (sockets.All(static socket => socket.About is not { Length: > 0 }))
        {
            page.Append("**").Append(all).Append(":** ").AppendJoin(", ", sockets.Select(static socket => MarkdownText.Escaped(socket.Title))).AppendLine().AppendLine();
            return;
        }
        page.Append("| ").Append(one).Append(" | ").Append(words["handbook.about"]).AppendLine(" |").AppendLine("|---|---|");
        foreach (var socket in sockets) page.Append("| ").Append(MarkdownText.Escaped(socket.Title)).Append(" | ").Append(MarkdownText.Escaped(socket.About ?? "")).AppendLine(" |");
        page.AppendLine();
    }
}
