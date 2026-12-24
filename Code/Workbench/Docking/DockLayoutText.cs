// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fluxion.Workbench.Docking;

// The layout as a file.
public sealed partial class DockLayout
{
    private const int Digits = 4;
    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonDocumentOptions AsPeopleWrite = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>The layout as JSON. A tab that is nothing but its panel is written as that panel's id.</summary>
    public string ToJson()
    {
        var all = new JsonObject();
        if (From is not null) all["from"] = From;
        all["root"] = Text(Root);
        if (_closed.Count > 0) all["closed"] = new JsonArray([.. _closed.Select(closed => (JsonNode)new JsonObject
        {
            ["panel"] = closed.Panel, ["key"] = closed.Key, ["state"] = closed.State, ["beside"] = new JsonArray([.. closed.Beside.Select(key => (JsonNode)key)]),
            ["side"] = Name(closed.Side), ["index"] = closed.Index, ["share"] = Math.Round(closed.Share, Digits), ["home"] = Name(closed.Home),
        })]);
        return all.ToJsonString(Written) + "\n";
    }

    /// <summary>Reads a layout. Ids that no plugin gives are taken as they are.</summary>
    /// <exception cref="FormatException">The text is no layout.</exception>
    public static DockLayout FromJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, AsPeopleWrite);
            var layout = new DockLayout();
            layout.Root = layout.Node(document.RootElement.GetProperty("root"));
            if (layout.Root is DockStack only) layout.Tidy(only);
            foreach (var split in Splits(layout.Root).Reverse().ToArray()) layout.Straighten(split);
            layout.DropDoubles();
            if (document.RootElement.TryGetProperty("from", out var from)) layout.From = from.GetString();
            if (document.RootElement.TryGetProperty("closed", out var closed))
                foreach (var each in closed.EnumerateArray())
                    layout._closed.Add(new(Id(each.GetProperty("panel")), Id(each.GetProperty("key")), StateOf(each),
                        [.. each.GetProperty("beside").EnumerateArray().Select(Id)], Named<DockSide>(each, "side"), Whole(each, "index"), Number(each, "share", HalfShare), Named<DockHome>(each, "home")));
            return layout;
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new FormatException("this is no layout: " + error.Message, error);
        }
    }

    private static IEnumerable<DockSplit> Splits(DockNode node) => node is DockSplit split ? [split, .. split.Parts.SelectMany(Splits)] : [];

    private static JsonObject Text(DockNode node)
    {
        var text = new JsonObject();
        if (node.Parent is not null) text["share"] = Math.Round(node.Share, Digits);
        if (node is DockSplit split)
        {
            text[split.IsRow ? "row" : "column"] = new JsonArray([.. split.Parts.Select(Text)]);
            return text;
        }
        var stack = (DockStack)node;
        if (stack.Home != DockHome.None) text["home"] = Name(stack.Home);
        if (stack.Stays) text["stays"] = true;
        if (stack.HidesOneTab) text["hidesOneTab"] = true;
        text["tabs"] = new JsonArray([.. stack.Items.Select(tab => tab is { Number: 1, State: null } ? (JsonNode)tab.Panel
            : new JsonObject { ["panel"] = tab.Panel, ["number"] = tab.Number, ["state"] = tab.State })]);
        if (stack.Active is { } active && stack.Items.IndexOf(active) is > 0 and var index) text["active"] = index;
        return text;
    }

    private DockNode Node(JsonElement text)
    {
        var isRow = text.TryGetProperty("row", out var parts);
        if (isRow || text.TryGetProperty("column", out parts))
        {
            var split = new DockSplit(isRow) { Share = Share(text) };
            foreach (var part in parts.EnumerateArray())
                if (Node(part) is var node && node is not DockStack { Stays: false, Items.Count: 0 }) split.Insert(split.Parts.Count, node);
            if (split.Parts.Count == 0) return new DockStack { Share = split.Share };
            split.Even();
            return split;
        }
        var stack = new DockStack { Share = Share(text), Home = Named<DockHome>(text, "home"), Stays = Yes(text, "stays"), HidesOneTab = Yes(text, "hidesOneTab") };
        if (text.TryGetProperty("tabs", out var tabs))
            foreach (var each in tabs.EnumerateArray())
                stack.Items.Add(each.ValueKind == JsonValueKind.String ? new(Id(each), 1) { Stack = stack }
                    : new(Id(each.GetProperty("panel")), Math.Max(1, Whole(each, "number"))) { State = StateOf(each), Stack = stack });
        stack.Active = stack.Items.ElementAtOrDefault(Whole(text, "active")) ?? stack.Items.FirstOrDefault();
        return stack;
    }

    /// <summary>A file written by hand may name a tab twice; the first one stays.</summary>
    private void DropDoubles()
    {
        var seen = new HashSet<string>();
        foreach (var tab in Tabs.ToArray())
        {
            if (seen.Add(tab.Key)) continue;
            var stack = tab.Stack;
            TakeOut(tab);
            Tidy(stack);
        }
    }

    private static string Id(JsonElement text) => text.GetString() is { Length: > 0 } id ? id : throw new FormatException("this is no layout: a panel has no id");
    private static double Share(JsonElement text) => Math.Max(LeastShare, Number(text, "share", 1));
    private static double Number(JsonElement text, string name, double otherwise) => text.TryGetProperty(name, out var value) ? value.GetDouble() : otherwise;
    private static int Whole(JsonElement text, string name) => text.TryGetProperty(name, out var value) ? value.GetInt32() : 0;
    private static bool Yes(JsonElement text, string name) => text.TryGetProperty(name, out var value) && value.GetBoolean();
    private static string? StateOf(JsonElement text) => text.TryGetProperty("state", out var value) ? value.GetString() : null;
    private static string Name<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();
    private static T Named<T>(JsonElement text, string name) where T : struct, Enum =>
        text.TryGetProperty(name, out var value) && Enum.TryParse<T>(value.GetString(), ignoreCase: true, out var named) ? named : default;
}
