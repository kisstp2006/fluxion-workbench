// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Tests;

static class ThemeTests
{
    private const float Words = 4.5f, Marks = 3f;

    public static void Run()
    {
        ConvertsColours();
        TintsAsDrawn();
        TurnsWithTheAccent();
        KeepsContrast();
        ReadsFiles();
    }

    public static ThemeFile? File_(string id) => Path.Combine(Check.Data, "Themes", id.Replace("fluxion.", "") + ".json") is var file && File.Exists(file) ? ThemeFile.Parse(File.ReadAllText(file)) : null;

    private static float Apart(Color one, string other) => Color.TryParse(other, out var colour) ? OkLab.Distance(one, colour) : float.NaN;

    private static void ConvertsColours()
    {
        foreach (var text in (string[])["#2fd0c2", "#191919", "#ffffff", "#000000", "#ff8a80", "#0b1f1d"])
        {
            Color.TryParse(text, out var colour);
            Check.Same(OkLab.Of(colour).ToColor().ToHex(), text);
        }
        Check.True(Math.Abs(OkLab.Contrast(Color.White, Color.Black) - 21) < 0.01f);
    }

    /// <summary>With half of the accent the grounds are those the look was drawn with.</summary>
    private static void TintsAsDrawn()
    {
        const float SameToTheEye = 0.012f;
        var theme = Theme.Of("fluxion.dark", File_);
        foreach (var (name, drawn) in ((string, string)[])[(Ink.Window, "#111716"), (Ink.Panel, "#1C2423"), (Ink.Menu, "#212B29"), (Ink.Raised, "#263331"), (Ink.Around, "#0C1211")])
            Check.True(Apart(theme[name], drawn) < SameToTheEye, $"{name} is {theme[name].ToHex()}, and was drawn {drawn}");
        // What the pointer is on, cards and their heads are of the same colour as the panels, not greyer.
        var shades = new Interface.Shades(theme);
        foreach (var (shade, drawn) in ((Color, string)[])[(shades.Raised, "#263331"), (shades.Hover, "#304240"), (shades.Card, "#1F2927"), (shades.CardHead, "#22302E"), (shades.Line, "#2F3F3D")])
            Check.True(Apart(shade, drawn) < 0.008f, $"{shade.ToHex()} was drawn {drawn}");
        // High contrast has words read well on every ground, and edges.
        var high = Theme.Of("fluxion.dark", File_, new() { HighContrast = true });
        Check.True(new Interface.Shades(high).Edges && OkLab.Contrast(high[Ink.Quiet], high[Ink.Raised]) >= 7 && OkLab.Contrast(high[Ink.Line], high[Ink.Panel]) >= 4.5);
        foreach (var strong in (Theme[])[high, Theme.Of("fluxion.high-contrast", File_)])
        {
            var drawn = new Interface.Shades(strong);
            Check.True(drawn.PanelEdges && OkLab.Contrast(drawn.Line, drawn.Window) >= 3, "panels of the window's own colour have an edge");
            Check.True(OkLab.Contrast(drawn.Groove, drawn.Card) >= 3, "and the line of a slider is seen");
        }
        Check.True(!shades.PanelEdges && shades.Groove == shades.Well, "which other themes do without");
        var plain = Theme.Of("fluxion.dark", File_, new() { Tint = 0 });
        Check.Same(plain[Ink.Panel].ToHex(), "#242424");
        // A grey accent gives no hue.
        var grey = OkLab.Of(Theme.Of("fluxion.dark", File_, new() { Accent = Color.Hex(0xE8E8E8), Tint = 100 })[Ink.Panel]);
        Check.True(grey.Chroma < 0.001f);
    }

    private static void TurnsWithTheAccent()
    {
        var orange = Theme.Of("fluxion.dark", File_, new() { Accent = Color.Hex(0xFF9E58), Tint = 50 });
        var (picked, accent) = (OkLab.Of(orange[Ink.Picked]), OkLab.Of(orange.Accent));
        Check.True(Math.Abs(picked.Hue - accent.Hue) < 12, $"picked has the hue {picked.Hue}, the accent {accent.Hue}");
        // Another theme's own accent does not turn what it chose beside it.
        Check.Same(Theme.Of("fluxion.light", File_)[Ink.Picked].ToHex(), "#bfe9e5");
        Check.Same(Theme.Of("fluxion.dark", File_)[Ink.Picked].ToHex(), "#0f4a46");
        Check.Same(Theme.Of("fluxion.dark", File_).MixedUpWith(Color.Hex(0xFF8A80)) is ["fault"], true);
        Check.Same(Theme.Of("fluxion.dark", File_).MixedUpWith(Color.Hex(0x2FD0C2)).Count, 0);
    }

    /// <summary>Whatever accent and however much of it: words and marks are read as well as they were on plain grey, or as well
    /// as they need.</summary>
    private static void KeepsContrast()
    {
        string[] words = [Ink.Text, Ink.Quiet, Ink.Done, Ink.Warning, Ink.Fault, Ink.Prefab, Ink.Copy, Ink.Folder], marks = [Ink.X, Ink.Y, Ink.Z, Ink.Edge];
        string[] grounds = [Ink.Window, Ink.Field, Ink.Panel, Ink.Menu, Ink.Raised];
        var worst = (Contrast: float.MaxValue, What: "");
        foreach (var id in (string[])["fluxion.dark", "fluxion.colour-safe", "fluxion.high-contrast", "fluxion.light"])
        {
            for (var hue = 0; hue < 360; hue += 30)
                foreach (var (lightness, chroma) in ((float, float)[])[(0.35f, 0.1f), (0.55f, 0.2f), (0.75f, 0.13f), (0.9f, 0.08f), (0.7f, 0.3f)])
                    foreach (var tint in (double[])[0, 25, 50, 100])
                    {
                        var theme = Theme.Of(id, File_, new() { Accent = Color.Oklch(lightness, chroma, hue), Tint = tint });
                        void Holds(string word, string ground, float needed)
                        {
                            var contrast = OkLab.Contrast(theme[word], theme[ground]);
                            if (contrast < worst.Contrast && needed == Words) worst = (contrast, $"{word} on {ground} in {id}, hue {hue}, tint {tint}");
                            Check.True(contrast >= needed, $"{word} on {ground} in {id}, accent {theme.Accent.ToHex()}, tint {tint}: {contrast:0.00}");
                        }
                        foreach (var ground in grounds)
                        {
                            foreach (var word in words) Holds(word, ground, Words);
                            foreach (var mark in marks) Holds(mark, ground, Marks);
                        }
                        foreach (var ground in (string[])[Ink.Picked, Ink.PickedHover, Ink.Hover])
                        {
                            Holds(Ink.Text, ground, Words);
                            Holds(Ink.Quiet, ground, Words);
                        }
                        Holds(Ink.OnAccent, Ink.Accent, Words);
                        foreach (var ground in (string[])[Ink.Window, Ink.Panel, Ink.Menu, Ink.Raised]) Holds(Ink.AccentText, ground, Words);
                    }
        }
        Console.WriteLine($"  the least contrast of words: {worst.Contrast:0.00}, {worst.What}");
    }

    private static void ReadsFiles()
    {
        var mine = ThemeFile.Parse("""{ "base": "fluxion.dark", "tint": 0, "colours": { "dialogue.answer": "#F2BDF7", "panel": "#303030" }, "sizes": { "row": 25 }, "later": 1 }""");
        var theme = Theme.Of("mine", id => id == "mine" ? mine : File_(id), new() { Scale = 1.5, Room = "roomy" });
        Check.Same(theme["dialogue.answer"].ToHex(), "#f2bdf7");
        Check.Same(theme[Ink.Panel].ToHex(), "#303030");
        Check.Same(theme["nobody.knows"], theme[Ink.Text]);
        Check.Same(theme.Pixels(Size.Row), 45);
        Check.Same(theme.Pixels(1), 2);
        Check.Same(Theme.Of(mine).Pixels(Size.Row), 25);
        Check.Same(ThemeFile.Parse(mine.ToJson()).ToJson(), mine.ToJson());
        // Two that stand on each other, and one that stands on nothing there is.
        Check.Same(Theme.Of("a", id => new() { Base = id == "a" ? "b" : "a" })[Ink.Text].ToHex(), "#ececec");
        Check.Same(Theme.Of("gone", _ => null)[Ink.Text].ToHex(), "#ececec");
        foreach (var text in (string[])["", "[]", """{ "accent": "blue" }""", """{ "tint": "much" }""", """{ "colours": { "panel": "#111111", "panel": "#222222" } }""", """{ "tinted": [null] }"""]) Check.Throws<FormatException>(() => ThemeFile.Parse(text));
    }
}
