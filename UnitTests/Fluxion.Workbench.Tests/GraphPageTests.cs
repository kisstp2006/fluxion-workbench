// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fluxion.Editor.GraphPages;
using Fluxion.Platform;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Graphs;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>What all kinds of graph need around their sheets: whether a wire leads round, places for what has none, how a sheet was looked at, and the list of nodes.</summary>
static partial class GraphPageTests
{
    private sealed class TrialSights() : GraphSights(null, "trial.json");

    public static void Run()
    {
        TellsWhatLeadsRound();
        PlacesTheRest();
        KeepsSights();
        ListsTheNodes();
        AsksForWordsThatAreThere();
    }

    private static void TellsWhatLeadsRound()
    {
        var random = new Random(7);
        for (var round = 0; round < 40; round++)
        {
            // Wires that go from a smaller number to a larger one lead nowhere round.
            const int Nodes = 12;
            var wires = Enumerable.Range(0, 16).Select(_ => (From: random.Next(Nodes - 1), By: random.Next(1, Nodes))).Select(static wire => (wire.From, To: Math.Min(wire.From + wire.By, Nodes - 1))).ToArray();
            var rounds = new GraphRounds<int>(wires);
            for (var asked = 0; asked < 200; asked++)
            {
                // One end is the same for a while, as with a wire in the hand.
                var (from, to) = (asked / 20 % 2 == 0 ? asked / 20 : random.Next(Nodes), asked / 20 % 2 == 1 ? asked / 20 : random.Next(Nodes));
                Check.Same(rounds.LeadsRound(from, to), Leads(wires, to, from), $"{from} into {to} of {string.Join(' ', wires)}");
            }
        }

        static bool Leads((int From, int To)[] wires, int from, int to) => from == to || wires.Any(wire => wire.From == from && Leads(wires, wire.To, to));
    }

    private static void PlacesTheRest()
    {
        List<GraphNode> nodes = [new("placed", "", new(100, 50)), .. Enumerable.Range(0, 8).Select(static index => new GraphNode("new" + index, "", default)), new("low", "", new(400, 500))];
        var placed = nodes.Where(static node => !node.Key.StartsWith("new", StringComparison.Ordinal)).ToArray();
        GraphPlaces.PlaceRest(nodes, placed.Contains, placed.Select(static node => node.At));
        Check.True(nodes[0] == placed[0] && nodes[^1] == placed[1], "those with a place keep it");
        var given = nodes.Skip(1).Take(8).Select(static node => node.At).ToArray();
        Check.True(given.All(static at => at.X >= 100 && at.Y > 500) && given.Distinct().Count() == 8, string.Join(' ', given));
    }

    private static void KeepsSights()
    {
        var sights = new TrialSights();
        Check.True(!sights.Of("one").IsKnown);
        sights.Keep("one", new() { At = new(3, 4), IsKnown = true });
        Check.True(sights.Of("one") is { IsKnown: true, At: { X: 3, Y: 4 } } && !sights.Of("two").IsKnown);
        sights.Turn("mix");
        sights.Turn("noise");
        sights.Turn("mix");
        Check.Same(string.Join(' ', sights.Favourites), "noise");
    }

    /// <summary>The list with a sheet beside it.</summary>
    private sealed class ListedNodes(Shell shell, OfferList list) : Panel
    {
        public TrialGraph Trial { get; } = new(shell);
        public override string Title => "Nodes";

        public override void Draw(PanelUi ui)
        {
            using var row = ui.Row(gap: 0, fills: true);
            using (ui.Column(300, fills: true)) list.Draw(ui, Trial.Canvas, () => Trial.Offers(null));
            using (ui.Column(fills: true)) Trial.Canvas.Draw(ui);
        }
    }

    private static void ListsTheNodes() => Check.InFolder(static folder =>
    {
        const float SearchLine = 16, FirstRow = 46;
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1000, Height = 700, UserFolder = folder });
        var sights = new TrialSights();
        var panel = new ListedNodes(shell, new(shell, sights) { MenuOf = static offer => offer.Id == "mix" ? [new("Its menu", static () => { })] : null });
        shell.AddPanel("test.nodes", "Branch", () => panel);
        var layout = new DockLayout();
        layout.Open("test.nodes");
        shell.UseLayout(layout);
        void Frames(int count = 3) { for (; count > 0; count--) shell.Frame(); }
        void Double(Vector2 at)
        {
            shell.PointerMoved(at.X, at.Y);
            Frames();
            shell.PointerButton(MouseButton.Left, true, 0, true);
            Frames(1);
            shell.PointerButton(MouseButton.Left, false, 0);
            Frames();
        }

        Frames();
        var top = panel.Trial.Canvas.InWindow(panel.Trial.Canvas.Sight.At).Y;
        Check.Same(panel.Trial.Graph.Nodes.Count, 0);
        Double(new(120, top + SearchLine));
        shell.Typed("lerp");
        Frames();
        // It is found by another name of it, and put on the sheet by a double click.
        Double(new(120, top + FirstRow));
        Check.Same(string.Join(' ', panel.Trial.Graph.Nodes.Select(static node => node.Title)), "Mix");
        // Letters that begin nothing find nothing, and that is said where the first would stand.
        shell.PointerMoved(900, top + FirstRow);
        shell.Typed("qxz");
        Frames();
        var nothing = Picture.Of(shell, "nodes-none");
        var ground = nothing[290, (int)(top + FirstRow)];
        int Marked(float row) => Enumerable.Range(0, 280).Sum(x => Enumerable.Range(-8, 16).Count(y => (nothing[x, (int)(top + row) + y] - ground).Length() > 0.1f));
        const float NextRow = 26;
        Check.True(Marked(FirstRow) > 40 && Marked(FirstRow + NextRow) == 0, $"{Marked(FirstRow)} and {Marked(FirstRow + NextRow)} pixels are drawn");
    });

    /// <summary>The names of the words, wherever they are asked for by one that stands whole in the code.</summary>
    [GeneratedRegex("Words(?:\\[|\\.Say\\()(?<asked>[^\\]),]*)")]
    private static partial Regex Asked();
    [GeneratedRegex("\"fluxion\\.(?<name>[^\"{]*[^\"{.])\"")]
    private static partial Regex Name();

    private static void AsksForWordsThatAreThere()
    {
        var root = typeof(GraphPageTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(static each => each.Key == "RepositoryRoot").Value!;
        string[] asked = [.. Directory.EnumerateFiles(Path.Combine(root, "Code"), "*.cs", SearchOption.AllDirectories).SelectMany(static file => Asked().Matches(File.ReadAllText(file)))
            .SelectMany(static match => Name().Matches(match.Groups["asked"].Value)).Select(static match => match.Groups["name"].Value).Distinct()];
        Check.True(asked.Contains("graph.bar.arrange") && asked.Contains("graph.nodes.star-off"), string.Join(' ', asked));
        foreach (var language in new[] { "en", "hu" })
        {
            using var words = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "Data", "words", language + ".json")));
            Check.Same(string.Join(' ', asked.Where(name => !words.RootElement.TryGetProperty(name, out _))), "", language);
        }
    }
}
