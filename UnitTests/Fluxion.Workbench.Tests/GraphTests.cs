// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Platform;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Graphs;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Timing;

namespace Fluxion.Workbench.Tests;

/// <summary>The sheet of a graph: how it is laid out, what the pointer and the keys do on it, the search, and how quick it is with many nodes.</summary>
static partial class GraphTests
{
    public static void Run()
    {
        FindsWhatIsMeant();
        FindsWords();
        FindsAmongThousands();
        KeepsItsSight();
        IsSeenInEveryTheme();
        OnASheet(static (_, trial, hand) =>
        {
            PicksAndMoves(trial, hand);
            Joins(trial, hand);
            ChangesFields(trial, hand);
            Searches(trial, hand);
            Orders(trial, hand);
        });
        OnASheet(static (_, trial, hand) => GivesUnplacedOnesTheirPlaces(trial, hand));
        OnASheet(static (_, trial, hand) =>
        {
            JoinsWhatRuns(trial, hand);
            HasSigns(trial, hand);
            LightsUp(trial, hand);
            TellsLastValues(trial, hand);
            StandsStill(trial, hand);
            ChoosesAndWrites(trial, hand);
            MeasuresOneAlone(trial, hand);
        });
        foreach (var theme in (string[])["dark", "light", "high-contrast", "colour-safe"]) OnASheet((_, trial, hand) => IsSeenAsADoor(trial, hand, theme));
        foreach (var theme in (string[])["dark", "light", "high-contrast", "colour-safe"]) OnASheet((_, trial, hand) => IsSeenAsAMachine(trial, hand, theme));
        OnASheet(static (_, trial, hand) =>
        {
            DrawsArrows(trial, hand);
            LeadsArrowsElsewhere(trial, hand);
            PicksArrows(trial, hand);
            OrdersCards(trial, hand);
            WalksOverCards(trial, hand);
        });
        OnASheet(static (_, trial, hand) => IsQuickWithManyCards(trial, hand));
        OnASheet(static (_, trial, hand) => LightsManyQuickly(trial, hand));
        OnASheet(static (_, trial, hand) => IsQuickWithMany(trial, hand));
    }

    // ---- Without a window

    private static void FindsWhatIsMeant()
    {
        GraphOffer[] offers =
        [
            new("sharpen", "Colour mixer") { Group = "Mixing" }, new("mix", "Mix") { Group = "Mixing", IsEveryday = true, OtherNames = ["Lerp"] }, new("noise", "Cloudy noise") { Group = "Noise", IsEveryday = true, Help = "Spots like those of smoke or a mixture" },
            .. Enumerable.Range(0, 20).Select(static index => new GraphOffer("rare" + index, "Rare " + index) { Group = "Rare" }),
        ];
        string Found(string typed, params string[] recent) => string.Join(' ', GraphFound.Of(typed, offers, [], recent).Rows.Select(static row => row.Offer?.Id ?? $"[{row.Group}]").Take(5));
        Check.Same(Found(""), "[Mixing] mix [Noise] noise");
        Check.Same(Found("", "noise"), "noise [Mixing] mix");
        Check.Same(Found("mix"), "mix sharpen");
        Check.Same(Found("lerp"), "mix");
        Check.Same(Found("clo no"), "noise");
        Check.Same(Found("rare 1").Split(' ')[0], "rare1");
        Check.Same(Found("rare", "rare7").Split(' ')[0], "rare7");
        Check.Same(Found("nothing like it"), "");
        var number = GraphFound.Of("0.5", offers, [new("number", "0.5")], []);
        Check.True(number is { Count: 1, FirstOffer: 0 });
        // What is not shown is counted, and seen when it is asked for: rare ones, and those that only their help speaks of.
        Check.Same(Found("smoke"), "noise");
        Check.Same(Found("moke"), "");
        Check.True(GraphFound.Of("", offers, [], []) is { Count: 2, All: 23 } && GraphFound.Of("", offers, [], [], showsAll: true) is { Count: 23, All: 23 });
        var mix = GraphFound.Of("mix", offers, [], []);
        Check.True(mix is { Count: 2, All: 3 }, $"{mix.Count} of {mix.All}");
        Check.Same(string.Join(' ', GraphFound.Of("mix", offers, [], [], showsAll: true).Rows.Select(static row => row.Offer!.Id)), "mix sharpen noise");
    }

    /// <summary>Among what an engine has for graphs, in a language that has accents.</summary>
    private static void FindsWords()
    {
        GraphOffer[] offers =
        [
            new("order", "Sorban egymás után") { Group = "Futás", OtherNames = ["Sequence", "order steps"], Help = "Minden úton végigmegy, egymás után, azonnal." }, new("orbit", "Legkisebb távolság") { Group = "Kamera", OtherGroup = "Camera", OtherNames = ["Lowest", "Orbit.Lowest"] },
            new("quit", "Billentyű") { Group = "Játék", OtherNames = ["Key", "Quit.Key"] }, new("lamp", "Kültéri lámpa") { Group = "Fény", OtherNames = ["Outdoor lamp"] }, new("open", "Ajtó nyitása") { Group = "Nyílászárók", OtherNames = ["Open the door"] },
            new("angles", "Fordulás szögekbe") { Group = "Mozgatás", OtherNames = ["Turn to angles in 3D", "Gliding3D.TurnTo", "door", "swing", "nyílik"], Help = "Lassan, ahogy egy ajtó fordul." }, new("close", "Becsukódás") { Group = "Ajtók" },
        ];
        var search = new OfferSearch(offers);
        string Found(string typed) => string.Join(' ', search.Find(typed).Select(static found => found.Offer.Id));
        // Letters far apart are nothing, the beginning of a word goes before its inside, and a title before all else.
        Check.Same(Found("door"), "open angles");
        Check.Same(Found("ajto"), "open close angles");
        Check.Same(Found("AJTÓ"), "open close angles");
        Check.Same(Found("ajto\u0301"), "open close angles");
        Check.Same(Found("fordul"), "angles");
        Check.Same(Found("turn"), "angles");
        Check.Same(Found("3d tur"), "angles");
        Check.Same(Found("lamp"), "lamp");
        // Only what words begin with, and only as nothing better is there.
        Check.Same(Found("tta"), "angles");
        Check.Same(Found("otd"), "open");
        Check.Same(Found("fosz"), "angles");
        Check.Same(Found("qxz"), "");
        Check.Same(Found("orb"), "orbit order");
        Check.Same((Found("kamera"), Found("camera")), ("orbit", "orbit"));
        // Its help alone speaks of a door: such ones are counted, and wait until they are asked for.
        Check.True(GraphFound.Of("ajto", offers, [], []) is { Count: 2, All: 3 } && GraphFound.Of("lassan", offers, [], []) is { Count: 1, All: 1 });
        // What is for another kind of thing comes behind all that is called so, also where it is for every day; what must be turned on first comes after all, under a line of its own.
        GraphOffer[] turns = [new("space", "Turn") { IsForOthers = true, IsEveryday = true }, new("off", "Turn") { Lacks = "Animation" }, new("flat", "Turn"), new("near", "Return"), new("far", "Turn on")];
        string Rows(string typed) => string.Join(' ', GraphFound.Of(typed, turns, [], ["space"]).Rows.Select(static row => row.Offer?.Id ?? "-"));
        Check.Same(Rows("turn"), "flat far space near - off");
        Check.Same(Rows(""), "space flat near far");
        // In a flat game what turns a thing there goes before what turns a head in a room, even where only its other names have what was typed.
        var flat = new OfferSearch([new("headset", "Fordulás") { IsForOthers = true }, new("angle", "Elfordítás 2D-ben") { OtherNames = ["fordul", "fordulás"] }]);
        Check.Same(string.Join(' ', flat.Find("fordul").Select(static found => found.Offer.Id)), "angle headset");
        // A title in another language is found as a title, and goes before a word for the search in that language.
        var spin = new OfferSearch([new("wheel", "Kerék") { OtherTitle = "Wheel", NamesElsewhere = ["rotation"] }, new("spun", "Forgás beállítása") { OtherTitle = "Set rotation" }, new("spin", "Forgás") { OtherTitle = "Rotation" }]);
        Check.Same(string.Join(' ', spin.Find("rotation").Select(static found => found.Offer.Id)), "spin spun wheel");
        Check.Same(string.Join(' ', spin.Find("forgas").Select(static found => found.Offer.Id)), "spin spun");
        // What fits in the language that is shown goes before what fits in another alone, and the inside of a word tells nothing but in the title that is seen.
        var sounds = new OfferSearch([
            new("attach", "Ráakasztás egy dologra") { OtherTitle = "Attach to a thing", NamesElsewhere = ["hang", "parent"], IsEveryday = true }, new("scene", "Másik jelenet megnyitása") { OtherTitle = "Change the scene", NamesElsewhere = ["Scenes.Change"] },
            new("noise", "Háttérhang") { OtherTitle = "Background noise" }, new("play", "Hang lejátszása") { OtherTitle = "Play a sound" }, new("if", "Ha") { OtherTitle = "If" }, new("far", "Kifelé") { OtherTitle = "Outwards" }]);
        Check.Same(string.Join(' ', sounds.Find("hang").Select(static found => found.Offer.Id)), "play noise attach");
        // All of a title in another language is meant, before letters that are inside of a word here.
        Check.Same(string.Join(' ', sounds.Find("if").Select(static found => found.Offer.Id)), "if far");
        // What does something goes before a value that is called so, an everyday one first, unless all of the value's title is typed.
        var turning = new OfferSearch([
            new("follows", "Vele fordul") { IsValue = true, OtherTitle = "Top level" }, new("away", "Elfordítás oldalra") { OtherNames = ["fordul", "forgás"] }, new("slowly", "Elfordítás 3D-ben") { OtherNames = ["fordul"], IsEveryday = true },
            new("spin", "Forgás") { IsValue = true, OtherTitle = "Rotation" }, new("set", "Forgás beállítása") { IsValue = true, OtherTitle = "Set rotation" }]);
        Check.Same(string.Join(' ', turning.Find("fordul").Select(static found => found.Offer.Id)), "slowly away follows");
        Check.Same(string.Join(' ', turning.Find("forgas").Select(static found => found.Offer.Id)), "spin away set");
        Check.Same(string.Join(' ', turning.Find("rotation").Select(static found => found.Offer.Id)), "spin set");
        // The letters that were typed are marked in the title where they stand in it, and nothing is where another name was found.
        Check.Same(string.Join(' ', QuickMatch.Places("ajto", "Az ajtó", onlyMeant: true)), "3 4 5 6");
        Check.Same(string.Join(' ', QuickMatch.Places("fsz", "Fordulás szögekbe", onlyMeant: true)), "0 9 10");
        Check.Same(QuickMatch.Places("door", "Sorban egymás után, odébb, or", onlyMeant: true).Count, 0);
    }

    /// <summary>A key that is typed is answered at once among more than any engine has.</summary>
    private static void FindsAmongThousands()
    {
        const int Many = 5000, Rounds = 40;
        // On a computer with nothing else to do it takes less than 2.
        const double MostMilliseconds = 4;
        var random = new Random(3);
        string[] parts = ["tu", "do", "an", "gles", "in", "3D", "play", "so", "und", "set", "co", "lour", "spe", "ed", "moz", "gat", "ás", "sző", "ge", "kbe", "aj", "tó", "he", "ly"];
        string[] words = ["Turn", "door", "ajtó", "to", "angles", .. Enumerable.Range(0, 200).Select(_ => string.Concat(random.GetItems(parts, 1 + random.Next(3))))];
        string Text(int count) => string.Join(' ', Enumerable.Range(0, count).Select(_ => words[random.Next(words.Length)]));
        var offers = Enumerable.Range(0, Many).Select(index => new GraphOffer("offer" + index, Text(3) + " " + index) { Group = Text(1), Help = Text(12), OtherNames = [Text(1), Text(1)], OtherTitle = Text(3), NamesElsewhere = [$"Class{index}.{Text(1)}", Text(1), Text(1)], IsEveryday = index % 9 == 0, IsValue = index % 3 == 0 }).ToArray();
        var clock = Stopwatch.StartNew();
        var search = new OfferSearch(offers);
        var laid = clock.Elapsed.TotalMilliseconds;
        // A shared computer may halt a try in the midst of it: the quickest of several is what it takes.
        var slowest = ((string[])["d", "do", "door", "ajto", "turn door", "tta", "qxz"]).Select(typed => (Typed: typed, Least: Enumerable.Range(0, Rounds).Min(round =>
        {
            clock.Restart();
            _ = GraphFound.Of(typed, search, [], []);
            return clock.Elapsed.TotalMilliseconds;
        }))).ToArray();
        Console.WriteLine($"  {Many} offers laid out in {laid:F2} ms; " + string.Join(", ", slowest.Select(static each => $"\"{each.Typed}\" {each.Least:F2}")));
        Check.True(slowest.All(static each => each.Least < MostMilliseconds), string.Join(", ", slowest));
    }

    private static void KeepsItsSight()
    {
        var sight = new GraphSight { At = new(12.5f, -40), HasMap = false, IsKnown = true };
        sight.Opened.Add("clouds");
        sight.Step(-3, new(100, 50));
        var again = GraphSight.Of(sight.ToString());
        Check.True(again.At == sight.At && again.Zoom == sight.Zoom && !again.HasMap && again.IsKnown && again.Opened.SetEquals(sight.Opened), again.ToString());
        foreach (var text in (string?[])[null, "", "{}", "[1]", "{\"Zoom\":0}", "{\"Zoom\":-1}"]) Check.True(!GraphSight.Of(text).IsKnown, text ?? "null");
        // What the pointer is on stays under it.
        var (about, before) = (new Vector2(300, 200), sight.At + new Vector2(300, 200) / sight.Zoom);
        foreach (var by in (int[])[1, 1, 5, -9, 30, -40, 12]) sight.Step(by, about);
        Check.True(Vector2.Distance(sight.At + about / sight.Zoom, before) < 0.05f);
    }

    private static void IsSeenInEveryTheme()
    {
        const float Words = 4.5f, Marks = 3f;
        string[] families = ["picture", "place", "noise", "shape", "maths", "mixing", "value", "surface", "event", "flow", "logic", "call", "variable", "own", "other"];
        string[] types = ["number", "whole", "yes-no", "colour", "colour-alpha", "vector2", "vector", "vector4", "surface", "displacement", "text", "truth", "thing", "asset", "run"];
        foreach (var id in (string[])["fluxion.dark", "fluxion.light", "fluxion.high-contrast", "fluxion.colour-safe"])
        {
            var theme = Theme.Of(id, ThemeTests.File_);
            void Holds(string mark, string ground, float needed) =>
                Check.True(OkLab.Contrast(theme[mark], theme[ground]) >= needed, $"{mark} on {ground} in {id}: {OkLab.Contrast(theme[mark], theme[ground]):0.00}");
            foreach (var family in families) Holds("graph.header.text", "graph.family." + family, Words);
            Holds("graph.header.text", "graph.pill", Words);
            foreach (var type in types)
            {
                Holds("graph.type." + type, "graph.node", Marks);
                Holds("graph.type." + type, "graph.ground", Marks);
            }
            Holds("graph.stop", "graph.node", Marks);
            Holds("graph.stop", "graph.header.text", Marks);
            Holds(Ink.Text, "graph.node", Words);
            Holds(Ink.Quiet, "graph.node", Words);
            // No two types that meet in a graph look alike, by their colour or by their shape.
            foreach (var one in types)
                foreach (var other in types)
                    if (string.CompareOrdinal(one, other) < 0)
                        Check.True(OkLab.Distance(theme["graph.type." + one], theme["graph.type." + other]) > 0.05f || theme.SizeOf("graph.shape." + one) != theme.SizeOf("graph.shape." + other), $"{one} and {other} look alike in {id}: {OkLab.Distance(theme["graph.type." + one], theme["graph.type." + other]):0.000}");
        }
    }

    // ---- In a window

    /// <summary>A hand on the sheet: places are those of the graph.</summary>
    private sealed class HandOn(Shell shell, TrialGraph trial)
    {
        public Shell Shell => shell;
        public GraphCanvas Canvas => trial.Canvas;

        public void Frames(int count = 3)
        {
            for (var frame = 0; frame < count; frame++) shell.Frame();
        }

        public Vector2 Title(string node) => Canvas.Laid.Find(node)!.At + new Vector2(60, 12);
        public Vector2 Socket(string node, string socket, bool isOutput = false) => Canvas.Laid.Find(node) is { } box ? box.SocketOf(box.RowOf(socket, isOutput)) : default;
        /// <summary>A place in the field of a row, by its share from the left.</summary>
        public Vector2 Field(string node, string input, float share = 0.5f)
        {
            var box = Canvas.Laid.Find(node)!;
            var row = box.RowOf(input, false);
            return new(box.End.X - 7 - box.Rows[row].FieldWidth * (1 - share), box.MiddleOf(row));
        }

        public void To(Vector2 place)
        {
            MoveTo(Canvas.InWindow(place));
            Frames(1);
        }

        private void MoveTo(Vector2 pointer) => shell.PointerMoved(pointer.X, pointer.Y);

        public void Press(MouseButton button = MouseButton.Left, Mods held = 0, bool isDouble = false) => Turn(button, true, held, isDouble);
        public void Release(MouseButton button = MouseButton.Left, Mods held = 0) => Turn(button, false, held);

        private void Turn(MouseButton button, bool down, Mods held, bool isDouble = false)
        {
            shell._madeUpHeld = down ? held : 0;
            shell.PointerButton(button, down, held, isDouble);
            Frames(1);
        }

        public void Click(Vector2 place, Mods held = 0, MouseButton button = MouseButton.Left)
        {
            shell.PointerMoved(1, 1);
            Frames(1);
            To(place);
            Press(button, held);
            Release(button, held);
            Frames();
        }

        public void Drag(Vector2 from, Vector2 to, Mods held = 0, MouseButton button = MouseButton.Left)
        {
            Hold(from, to, held, button);
            Release(button, held);
            Frames();
        }

        /// <summary>Drags and does not let go.</summary>
        public void Hold(Vector2 from, Vector2 to, Mods held = 0, MouseButton button = MouseButton.Left)
        {
            var (first, last) = (Canvas.InWindow(from), Canvas.InWindow(to));
            shell.PointerMoved(1, 1);
            MoveTo(first);
            Frames(1);
            Press(button, held);
            const int Steps = 4;
            for (var step = 1; step <= Steps; step++)
            {
                MoveTo(Vector2.Lerp(first, last, (float)step / Steps));
                Frames(1);
            }
        }

        public void Key(Key key, Mods held = 0)
        {
            shell.KeyTurned(key, KeyAction.Press, held);
            shell.KeyTurned(key, KeyAction.Release, held);
            Frames();
        }

        public void Type(string words)
        {
            foreach (var letter in words) shell.Typed(letter.ToString());
            Frames();
        }

        public void Picture(string name)
        {
            Frames();
            shell.SavePicture(Path.Combine(Path.GetTempPath(), $"workbench-{name}.png"));
        }
    }

    private static void OnASheet(Action<Shell, TrialGraph, HandOn> test) => Check.InFolder(folder =>
    {
        const string Id = "test.graph";
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1500, Height = 950, UserFolder = folder });
        var trial = new TrialGraph(shell) { Graph = TrialGraph.Moss() };
        shell.AddPanel(Id, "Branch", () => trial);
        var layout = new DockLayout();
        layout.Open(Id);
        shell.UseLayout(layout);
        var hand = new HandOn(shell, trial);
        hand.Frames(6);
        test(shell, trial, hand);
        trial.Canvas.Dispose();
    });

    private static Vector2 At(TrialGraph trial, string node) => trial.Graph.Nodes.First(each => each.Key == node).At;
    private static string Picked(TrialGraph trial) => string.Join(' ', trial.Canvas.Picked.Order());
    private static bool Has(TrialGraph trial, string from, string output, string to, string input) => trial.Graph.Wires.Contains(TrialGraph.Wire(from, output, to, input));

    /// <summary>All as it was at first, with everything in sight at its own size or smaller.</summary>
    private static void Anew(TrialGraph trial, HandOn hand)
    {
        trial.Graph = TrialGraph.Moss();
        trial.Asked.Clear();
        trial.Steps.Clear();
        trial.EndStep();
        trial.Canvas.PickNone();
        trial.Canvas.Frame(all: true);
        hand.Frames();
    }

    private static void PicksAndMoves(TrialGraph trial, HandOn hand)
    {
        Anew(trial, hand);
        hand.Picture("graph");
        hand.Click(hand.Title("mixed"));
        Check.Same(Picked(trial), "mixed");
        hand.Click(hand.Title("end"), Mods.Shift);
        Check.Same(Picked(trial), "end mixed");
        hand.Click(hand.Title("end"), Mods.Shift);
        Check.Same(Picked(trial), "mixed");
        hand.Click(new(500, 40));
        Check.Same(Picked(trial), "");
        Check.Same(trial.Asked.Count, 0, "picking changes nothing");

        // A box takes what it touches; with Shift it adds, with Alt it takes away.
        hand.Drag(new(290, 100), new(330, 640));
        Check.Same(Picked(trial), "mixed rough");
        hand.Drag(new(600, 150), new(700, 260), Mods.Shift);
        Check.Same(Picked(trial), "end mixed rough");
        hand.Drag(new(600, 150), new(700, 260), Mods.Alt);
        Check.Same(Picked(trial), "mixed rough");

        // All that are picked go along, as one step, and the one taken lies on the grid.
        hand.Drag(hand.Title("mixed"), hand.Title("mixed") + new Vector2(61, 130));
        Check.Same(trial.Asked.Count, 1);
        Check.Same(At(trial, "rough") - At(trial, "mixed"), new Vector2(0, 288));
        Check.True(At(trial, "mixed") is var moved && moved != new Vector2(312, 144) && moved == new Vector2(MathF.Round(moved.X), MathF.Round(moved.Y)), At(trial, "mixed").ToString());
        trial.TakeBack();
        hand.Frames();

        // Near the edge of another it stands in a line with that.
        trial.Canvas.PickNone();
        hand.Drag(hand.Title("rough"), hand.Title("rough") + new Vector2(5 - 312 + 624, 100));
        Check.Same(At(trial, "rough").X, 624f, "drawn to the edge of another node");
        // With Alt it goes wherever the pointer does.
        hand.Drag(hand.Title("rough"), hand.Title("rough") + new Vector2(15.5f, 40), Mods.Alt);
        Check.True(MathF.Abs(At(trial, "rough").X - 639.5f) < 1.1f, At(trial, "rough").ToString());

        // Escape puts back what is in the hand.
        Anew(trial, hand);
        hand.Hold(hand.Title("end"), hand.Title("end") + new Vector2(0, 200));
        hand.Key(Key.Escape);
        hand.Release();
        hand.Frames();
        Check.True(trial.Asked.Count == 0 && hand.Canvas.Laid.Find("end")!.At == At(trial, "end"), "it is where it was");

        // A group takes along what lies in it, and is made larger by its corner. It is not drawn to the edge of the sheet, where the view goes on for as long as it is held.
        trial.Canvas.Sight.At -= new Vector2(0, 100);
        hand.Frames();
        hand.Drag(new(60, -36), new(60, -36 - 96));
        Check.Same(At(trial, "moss"), new Vector2(0, -96));
        Check.Same(At(trial, "bark"), new Vector2(0, 192));
        Check.Same(At(trial, "clouds"), new Vector2(0, 612), "what lies below it stays");
        Check.Same(trial.Asked.Count, 1);
        var group = trial.Graph.Groups[0];
        hand.Drag(group.At + group.Size - new Vector2(4), group.At + group.Size + new Vector2(44));
        Check.Same(trial.Graph.Groups[0].Size, group.Size + new Vector2(48));

        // The view goes by the wheel and the middle button, and that is no step.
        var (steps, at) = (trial.Asked.Count, trial.Canvas.Sight.At);
        hand.Drag(new(500, 40), new(560, 90), button: MouseButton.Middle);
        Check.True(Vector2.Distance(trial.Canvas.Sight.At, at - new Vector2(60, 50)) < 1, trial.Canvas.Sight.At.ToString());
        at = trial.Canvas.Sight.At;
        hand.Drag(new(500, 40), new(480, 60), button: MouseButton.Right);
        Check.True(Vector2.Distance(trial.Canvas.Sight.At, at - new Vector2(-20, 20)) < 1, trial.Canvas.Sight.At.ToString());
        var zoom = trial.Canvas.Sight.Zoom;
        hand.To(new(500, 40));
        hand.Shell.Wheel(0, 1, 0);
        hand.Frames();
        Check.True(trial.Canvas.Sight.Zoom > zoom && trial.Asked.Count == steps);
    }

    private static void Joins(TrialGraph trial, HandOn hand)
    {
        Anew(trial, hand);
        // What is dropped from elsewhere finds the input under it by its whole row.
        Check.Same(hand.Canvas.InputAt(hand.Canvas.InWindow(hand.Socket("end", "roughness") + new Vector2(30, 0))), new GraphEnd("end", "roughness", false));
        Check.True(hand.Canvas.InputAt(hand.Canvas.InWindow(hand.Title("end"))) is null && hand.Canvas.InputAt(hand.Canvas.InWindow(hand.Socket("moss", "r", true))) is null, "a header and an output take nothing");
        // From an output to an input that has one: the one before is gone.
        hand.Hold(hand.Socket("moss", "r", true), hand.Socket("end", "roughness") + new Vector2(-14, 4));
        hand.Picture("graph-wire");
        Check.True(hand.Canvas.Laid.Find("end")!.Fits is { } fits && fits.Count(static fit => fit == GraphFit.Yes) == 4, "those that fit are known");
        hand.Release();
        hand.Frames();
        Check.True(Has(trial, "moss", "r", "end", "roughness") && !Has(trial, "rough", "out", "end", "roughness") && trial.Asked.Count == 1, string.Join(" | ", trial.Asked));

        // On the body of a node it goes to the first input that fits.
        hand.Drag(hand.Socket("bark", "out", true), hand.Title("end"));
        Check.True(Has(trial, "bark", "out", "end", "colour"));

        // Backwards, from an input that has none.
        hand.Drag(hand.Socket("end", "metal"), hand.Socket("rough", "out", true));
        Check.True(Has(trial, "rough", "out", "end", "metal"));

        // One that is there is taken off by its input, and let go of in the open it is gone.
        hand.Drag(hand.Socket("end", "metal"), new(560, 700));
        Check.True(!Has(trial, "rough", "out", "end", "metal") && trial.Asked[^1] == "Cut");
        // Or it comes to another.
        hand.Drag(hand.Socket("end", "colour"), hand.Socket("mixed", "bg"));
        Check.True(Has(trial, "bark", "out", "mixed", "bg") && !Has(trial, "bark", "out", "end", "colour") && !Has(trial, "moss", "out", "mixed", "bg"));

        // What fits only with something between asks how.
        var before = trial.Asked.Count;
        hand.Drag(hand.Socket("moss", "out", true), hand.Socket("end", "roughness"));
        Check.True(trial.Asked.Count == before && hand.Shell.Ui.IsMenuOpen, "a menu has the ways");
        hand.Picture("graph-ways");
        hand.Key(Key.Escape);

        // Wires are cut by a click with Alt, and by a line across them.
        Anew(trial, hand);
        var wire = hand.Canvas.Laid.Wires.First(each => each.Wire.To.Node == "end" && each.Wire.To.Socket == "roughness");
        hand.Click(wire.Curve.At(0.5f), Mods.Alt);
        Check.True(!trial.Graph.Wires.Contains(wire.Wire) && trial.Graph.Wires.Count == 4);
        hand.Hold(new(276, 60), new(276, 720), Mods.Control, MouseButton.Right);
        hand.Picture("graph-cut");
        hand.Release(MouseButton.Right, Mods.Control);
        hand.Frames();
        Check.Same(trial.Graph.Wires.Count, 1);
        Check.True(trial.Asked.Count == 2 && Has(trial, "mixed", "out", "end", "colour"));

        // A click picks one, and Delete takes it away; a double click bends it.
        Anew(trial, hand);
        wire = hand.Canvas.Laid.Wires.First(each => each.Wire.From.Node == "mixed");
        hand.Click(wire.Curve.At(0.5f));
        Check.Same(trial.Canvas.PickedWire, wire.Wire);
        trial.Canvas.Delete();
        hand.Frames();
        Check.True(!trial.Graph.Wires.Contains(wire.Wire));
        trial.TakeBack();
        hand.Frames();
        var place = wire.Curve.At(0.5f);
        hand.Click(place);
        hand.Press(isDouble: true);
        hand.Release();
        hand.Frames();
        Check.True(trial.Graph.Nodes.Any(static node => node.IsBend) && trial.Graph.Wires.Count == 6, "a bend stands in it");
        hand.Drag(hand.Canvas.Laid.Nodes[^1].At + new Vector2(6), place + new Vector2(0, 90));
        hand.Picture("graph-bend");

        // Its menu is about the place that was clicked, wherever the pointer went on to: a point, or a node found by its name.
        Anew(trial, hand);
        wire = hand.Canvas.Laid.Wires.First(each => each.Wire.From.Node == "mixed");
        place = wire.Curve.At(0.5f);
        hand.Click(place, button: MouseButton.Right);
        Check.Same(trial.Canvas.PickedWire, wire.Wire);
        hand.Shell.PointerMoved(4, 4);
        Check.True(Vector2.Distance(hand.Canvas.PlaceForNew, place) < 1, $"{hand.Canvas.PlaceForNew} for {place}");
        hand.Key(Key.Escape);
        hand.Click(place, button: MouseButton.Right);
        hand.Canvas.Bend();
        hand.Frames();
        Check.True(trial.Graph.Nodes[^1] is { IsBend: true, At: var bent } && Vector2.Distance(bent, place) < GraphLook.GridStep, "a point stands in it");
        Anew(trial, hand);
        hand.Click(place, button: MouseButton.Right);
        hand.Canvas.AskBetween();
        hand.Frames();
        hand.Type("mix");
        hand.Key(Key.Enter);
        Check.True(trial.Graph.Nodes[^1] is { Title: "Mix", Key: var stands } && Has(trial, "mixed", "out", stands, "bg") && Has(trial, stands, "out", "end", "colour") && !Has(trial, "mixed", "out", "end", "colour"), string.Join(" | ", trial.Asked));

        // A node without wires that is dropped on one goes between.
        Anew(trial, hand);
        trial.Graph = trial.Graph with { Nodes = [.. trial.Graph.Nodes, TrialGraph.Of("mix", "between", 624, 500)] };
        hand.Frames();
        wire = hand.Canvas.Laid.Wires.First(each => each.Wire.From.Node == "mixed");
        hand.Drag(hand.Title("between"), wire.Curve.At(0.5f) + new Vector2(-10, -20));
        Check.True(Has(trial, "mixed", "out", "between", "bg") && Has(trial, "between", "out", "end", "colour") && !Has(trial, "mixed", "out", "end", "colour") && trial.Asked.Count == 1, string.Join(" | ", trial.Asked));
    }

    private static void ChangesFields(TrialGraph trial, HandOn hand)
    {
        GraphField Of(string node, string input) => trial.Graph.Nodes.First(each => each.Key == node).Inputs.First(each => each.Name == input).Field!;
        Anew(trial, hand);
        trial.Canvas.Sight.Frame(new(0, 288), new(900, 900), new(1500, 900));
        hand.Frames();
        // A number is dragged, and all of it is one step.
        hand.Drag(hand.Field("clouds", "size"), hand.Field("clouds", "size") + new Vector2(100, 0));
        Check.True(Of("clouds", "size") is GraphNumber { Value: > 8 and < 20 } && trial.Steps.Count == 1, Of("clouds", "size").ToString());
        hand.Drag(hand.Field("clouds", "octaves"), hand.Field("clouds", "octaves") + new Vector2(400, 0));
        Check.True(Of("clouds", "octaves") is GraphNumber { Value: 8 }, "whole, and no more than there may be");
        // Escape puts it back.
        hand.Hold(hand.Field("clouds", "octaves"), hand.Field("clouds", "octaves") - new Vector2(100, 0));
        Check.True(Of("clouds", "octaves") is GraphNumber { Value: < 8 });
        hand.Key(Key.Escape);
        hand.Release();
        Check.True(Of("clouds", "octaves") is GraphNumber { Value: 8 });
        // A click has it typed.
        hand.Click(hand.Field("clouds", "size"));
        Check.True(hand.Shell.Ui.IsTyping);
        hand.Type("2.25");
        hand.Picture("graph-typed");
        hand.Key(Key.Enter);
        Check.True(Of("clouds", "size") is GraphNumber { Value: 2.25 } && !hand.Shell.Ui.IsTyping, Of("clouds", "size").ToString());
        // One of two numbers.
        hand.Click(hand.Field("bark", "times", 0.8f));
        hand.Type("7");
        hand.Key(Key.Enter);
        Check.True(Of("bark", "times") is GraphNumbers { Values: [4, 7] }, string.Join(' ', ((GraphNumbers)Of("bark", "times")).Values));
        // A tick, a list, a file.
        hand.Click(hand.Field("bark", "smooth"));
        Check.True(Of("bark", "smooth") is GraphTick { Value: false });
        hand.Click(hand.Field("bark", "file"));
        Check.Same(trial.Asked[^1], "choose bark.file");
        hand.Click(hand.Field("clouds", "kind"));
        hand.Picture("graph-list");
        hand.Key(Key.Down);
        hand.Key(Key.Enter);
        Check.True(Of("clouds", "kind") is GraphChoice { Value: "cells" }, Of("clouds", "kind").ToString());
        // A colour has its picker open.
        trial.Graph = trial.Graph with { Wires = [.. trial.Graph.Wires.Where(static wire => wire.To.Node != "mixed")] };
        hand.Frames();
        hand.Click(hand.Field("mixed", "fg"));
        Check.True(hand.Shell.Ui.IsPopupOpen);
        hand.Picture("graph-colour");
        hand.Key(Key.Escape);
        Check.True(!hand.Shell.Ui.IsPopupOpen);
        // From field to field with the keys.
        hand.Click(hand.Title("clouds"));
        trial.Canvas.NextField(back: false);
        hand.Frames();
        hand.Type("1");
        hand.Key(Key.Tab);
        Check.True(Of("clouds", "size") is GraphNumber { Value: 1 }, "what was typed counts when the next field is gone to");
        Check.True(hand.Shell.Ui.IsPopupOpen, "the list of the next field is open");
        trial.Canvas.NextField(back: false);
        hand.Frames();
        Check.True(!hand.Shell.Ui.IsPopupOpen);
        hand.Type("5");
        hand.Key(Key.Tab, Mods.Shift);
        Check.True(Of("clouds", "octaves") is GraphNumber { Value: 5 }, Of("clouds", "octaves").ToString());
        trial.Canvas.NextField(back: false);
        hand.Frames();
        hand.Type("2");
        hand.Key(Key.Enter);
        Check.True(Of("clouds", "octaves") is GraphNumber { Value: 2 } && !hand.Shell.Ui.IsTyping, Of("clouds", "octaves").ToString());
        hand.Key(Key.Escape);
        hand.Key(Key.Escape);
        // The seldom ones open.
        var rows = hand.Canvas.Laid.Find("clouds")!;
        hand.Click(new(rows.At.X + 40, rows.MiddleOf(rows.Rows.Length - 1)));
        Check.Same(hand.Canvas.Laid.Find("clouds")!.Rows.Length, rows.Rows.Length + 2);
        // Another title.
        trial.Canvas.Rename("clouds");
        hand.Frames();
        hand.Type("Where moss grows");
        hand.Key(Key.Enter);
        Check.Same(trial.Graph.Nodes.First(static node => node.Key == "clouds").Title, "Where moss grows");
        hand.Picture("graph-renamed");
    }

    private static void Searches(TrialGraph trial, HandOn hand)
    {
        Anew(trial, hand);
        // A new wire let go of in the open asks what it is to go to, and joins it.
        hand.Drag(hand.Socket("clouds", "out", true), new(560, 700));
        Check.True(hand.Shell.Ui is { IsPopupOpen: true, IsTyping: true });
        hand.Picture("graph-search");
        hand.Type("lerp");
        hand.Picture("graph-found");
        hand.Key(Key.Enter);
        Check.True(trial.Asked[^1] == "Add" && trial.Graph.Nodes[^1] is { Title: "Mix", Key: var made } && Has(trial, "clouds", "out", made, "bg") && Picked(trial) == made, $"{trial.Asked[^1]}, {Picked(trial)}");
        Check.True(!hand.Shell.Ui.IsPopupOpen && !hand.Shell.Ui.IsTyping);
        // A number that is typed is a node.
        trial.Canvas.Ask(new(300, 760));
        hand.Frames();
        hand.Type("0.75");
        hand.Key(Key.Enter);
        Check.True(trial.Graph.Nodes[^1] is { Title: "Number", Inputs: [{ Field: GraphNumber { Value: 0.75 } }] });
        // With the arrows another is taken.
        trial.Canvas.Ask(new(300, 760));
        hand.Frames();
        hand.Type("e");
        hand.Key(Key.Down);
        hand.Key(Key.Enter);
        var second = GraphFound.Of("e", trial.Offers(null), [], trial.Canvas.Sight.Recent);
        Check.True(trial.Asked[^1] == "Add");
        // Escape leaves all as it is.
        var before = trial.Asked.Count;
        trial.Canvas.Ask(new(300, 760));
        hand.Frames();
        hand.Key(Key.Escape);
        hand.Key(Key.Escape);
        Check.True(trial.Asked.Count == before && !hand.Shell.Ui.IsPopupOpen);
        // One that is there is gone to.
        trial.Canvas.AskWhere();
        hand.Frames();
        hand.Type("surf");
        hand.Key(Key.Enter);
        Check.Same(Picked(trial), "end");
        // A right click has a menu, and a double click opens.
        hand.Click(hand.Title("end"));
        hand.Press(isDouble: true);
        hand.Release();
        Check.Same(trial.Asked[^1], "open end");
    }

    private static void Orders(TrialGraph trial, HandOn hand)
    {
        Anew(trial, hand);
        trial.Canvas.Arrange();
        hand.Frames();
        hand.Picture("graph-arranged");
        Check.Same(trial.Asked.Count, 1);
        var boxes = hand.Canvas.Laid.Nodes;
        foreach (var wire in hand.Canvas.Laid.Wires) Check.True(wire.From.End.X < wire.To.At.X, $"{wire.Wire} goes to the right");
        foreach (var one in boxes)
            foreach (var other in boxes)
                Check.True(one == other || !one.Meets(other.At, other.End), $"{one.Node.Key} lies on {other.Node.Key}");
        // The same again changes nothing.
        trial.Canvas.Arrange();
        Check.Same(trial.Asked.Count, 1, "it is arranged already");

        Anew(trial, hand);
        trial.Canvas.Pick(["mixed", "rough", "end"]);
        trial.Canvas.Align(GraphSide.Top);
        Check.True(At(trial, "mixed").Y == 144 && At(trial, "rough").Y == 144 && At(trial, "end").Y == 144);
        trial.TakeBack();
        hand.Frames();
        trial.Canvas.Pick(["moss", "bark", "clouds"]);
        trial.Canvas.Spread(across: false);
        hand.Frames();
        float Room(string above, string below) => hand.Canvas.Laid.Find(below)!.At.Y - hand.Canvas.Laid.Find(above)!.End.Y;
        Check.True(MathF.Abs(Room("moss", "bark") - Room("bark", "clouds")) < 0.01f);

        // Copies, groups, and going along wires with the keys.
        Anew(trial, hand);
        trial.Canvas.Pick(["mixed", "end"]);
        Check.True(trial.Canvas.Copy() && trial.Canvas.CanPaste);
        trial.Canvas.Paste();
        hand.Frames();
        Check.True(trial.Graph.Nodes.Count == 8 && trial.Canvas.Picked.Count == 2 && !trial.Canvas.Picked.Contains("end"), "the copies are picked");
        trial.Canvas.GroupPicked();
        hand.Frames();
        hand.Type("Second try");
        hand.Key(Key.Enter);
        Check.Same(trial.Graph.Groups[^1].Title, "Second try");
        trial.Canvas.Pick(["clouds"]);
        trial.Canvas.Go(Vector2.UnitX);
        trial.Canvas.Go(Vector2.UnitX);
        Check.Same(Picked(trial), "end");
        trial.Canvas.Go(-Vector2.UnitX);
        Check.Same(Picked(trial), "mixed");
        hand.Picture("graph-copies");
        trial.Canvas.Delete();
        hand.Frames();
        Check.True(Picked(trial) == "" && trial.Graph.Nodes.Count == 7);
    }

    /// <summary>A file that a program wrote without places is arranged, and the first change that moves something writes them all.</summary>
    private static void GivesUnplacedOnesTheirPlaces(TrialGraph trial, HandOn hand)
    {
        trial.Graph = trial.Graph with { IsUnplaced = true, Nodes = [.. trial.Graph.Nodes.Select(static node => node with { At = default })] };
        trial.Canvas.Frame(all: true);
        hand.Frames();
        var shown = hand.Canvas.Laid.Nodes.ToDictionary(static box => box.Node.Key, static box => box.At);
        Check.True(shown.Values.Distinct().Count() == shown.Count);
        hand.Drag(hand.Title("end"), hand.Title("end") + new Vector2(0, 120));
        Check.True(!trial.Graph.IsUnplaced && trial.Steps.Count == 1);
        foreach (var node in trial.Graph.Nodes) Check.True(node.Key == "end" ? node.At != shown["end"] : node.At == shown[node.Key], node.Key);
    }

    private static void IsQuickWithMany(TrialGraph trial, HandOn hand)
    {
        const int Nodes = 2000, Wires = 3000, Rounds = 12;
        string[] kinds = ["mix", "noise", "picture", "number"];
        const int Down = 40;
        var nodes = Enumerable.Range(0, Nodes).Select(static index => TrialGraph.Of(index % 4 == 0 ? "mix" : index % 4 == 1 ? "noise" : index % 4 == 2 ? "mix" : "number", "n" + index, index / Down * 280, index % Down * 260)).ToArray();
        var wires = new Dictionary<GraphEnd, GraphWire>();
        string[] inputs = ["mix", "bg", "fg"];
        for (var index = Down; index < Nodes && wires.Count < Wires; index++)
            foreach (var input in nodes[index].Title == "Mix" ? inputs : [])
                if (nodes[(index * 7 + input.Length) % Down + index / Down * Down - Down] is var from && wires.Count < Wires) wires[new("n" + index, input, false)] = new(new(from.Key, "out", true), new("n" + index, input, false));
        double Timed(Action act)
        {
            var clock = Stopwatch.StartNew();
            act();
            return clock.Elapsed.TotalMilliseconds;
        }
        // The shortest one of several times, the middle one and the longest.
        (double Least, double Middle, double Most) Times(Action<int> act)
        {
            hand.Shell.Times.Forget();
            var times = Enumerable.Range(0, Rounds).Select(round => Timed(() => act(round))).Order().ToArray();
            if (Environment.GetEnvironmentVariable("FLUXION_TEST_TIMES") is not null) Console.WriteLine(WindowTimes.Written(hand.Shell.Times.Longest) + "\n");
            return (times[0], times[times.Length / 2], times[^1]);
        }
        GC.Collect();
        var model = new GraphModel(nodes, [.. wires.Values], []);
        var opened = Timed(() =>
        {
            trial.Graph = model;
            hand.Frames(1);
        });
        trial.Canvas.Frame(all: true);
        hand.Frames();
        hand.Picture("graph-many");
        var sight = trial.Canvas.Sight;
        var far = Times(round =>
        {
            sight.At += new Vector2(10, 5);
            hand.Shell.Redraw();
            hand.Frames(1);
        });
        // At the size where as much as possible is drawn in full.
        sight.Frame(new(0, 0), new(2600, 1500), new(1500, 900));
        hand.Frames();
        hand.Picture("graph-many-near");
        var near = Times(round =>
        {
            sight.At += new Vector2(4, 3);
            hand.Shell.Redraw();
            hand.Frames(1);
        });
        hand.Canvas.PickAll();
        hand.Frames();
        hand.Hold(hand.Title("n41"), hand.Title("n41") + new Vector2(30, 30));
        var moved = Times(round => hand.To(hand.Title("n41") + new Vector2(round % 2 * 24 - 12, 0)));
        var dropped = Timed(() => hand.Release());
        var changed = Times(round =>
        {
            trial.Do([new GraphChange.Give("n41", "size", new GraphNumber(round))]);
            hand.Shell.Redraw();
            hand.Frames(1);
        });
        hand.Canvas.PickNone();
        hand.Hold(hand.Socket("n41", "out", true), hand.Socket("n41", "out", true) + new Vector2(60, 10));
        var wire = Times(round => hand.To(hand.Socket("n41", "out", true) + new Vector2(60 + round * 5, 10)));
        hand.Key(Key.Escape);
        hand.Release();
        var arranged = Timed(() => trial.Canvas.Arrange());
        trial.TakeBack();
        hand.Frames();
        arranged = Math.Min(arranged, Timed(() => trial.Canvas.Arrange()));
        trial.TakeBack();
        hand.Frames();
        arranged = Math.Min(arranged, Timed(() => trial.Canvas.Arrange()));
        var placed = Times(_ => GraphArrange.Of(hand.Canvas.Laid.Nodes, hand.Canvas.Laid.Wires, default));
        Console.WriteLine($"  {Nodes} nodes, {wires.Count} wires (least, middle and most, ms): opened {opened:0.0}, far {Said(far)}, near {Said(near)}, all moved {Said(moved)}, dropped {dropped:0.0}, a number {Said(changed)}, a wire in the hand {Said(wire)}, arranged {arranged:0.0}, of that finding places {placed.Middle:0.0}");
        // A frame of the screen is 16 ms. Every round does the same, so that the shortest is what it takes: anything else on the machine lengthens some, and a busy one even most.
        const double Frame = 16, Opening = 100;
        foreach (var (what, least) in new[] { ("seen whole", far.Least), ("seen near", near.Least), ("all moved", moved.Least), ("a number changed", changed.Least), ("a wire in the hand", wire.Least) })
            Check.True(least < Frame, $"{what} takes {least:0.0} ms with {Nodes} nodes");
        Check.True(opened < Opening && dropped < Opening && arranged < Opening, $"opened {opened:0.0} ms, dropped {dropped:0.0} ms, arranged {arranged:0.0} ms");

        static string Said((double Least, double Middle, double Most) times) => $"{times.Least:0.0}/{times.Middle:0.0}/{times.Most:0.0}";
    }
}
