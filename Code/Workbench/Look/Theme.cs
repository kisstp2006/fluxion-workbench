// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.Workbench.Look;

/// <summary>What the user chose over a theme.</summary>
public sealed record ThemeChoices
{
    public const double SmallestScale = 1, LargestScale = 2;

    /// <summary>Another accent; null for the theme's own.</summary>
    public Color? Accent { get; init; }
    /// <summary>How much of the accent the grounds take on, 0 to 100; null for as much as the theme says.</summary>
    public double? Tint { get; init; }
    /// <summary>How round the corners of cards are, in pixels at 100 %; null for as round as the theme says.</summary>
    public double? Corner { get; init; }
    /// <summary>The room between things: <c>compact</c>, <c>normal</c> or <c>roomy</c>, or another a theme names.</summary>
    public string Room { get; init; } = "normal";
    /// <summary>Whether fields, buttons and cards have an edge drawn round them; null for as the theme says.</summary>
    public bool? Edges { get; init; }
    /// <summary>Words and lines stand out from their grounds more than they need to, and every edge is drawn.</summary>
    public bool HighContrast { get; init; }
    /// <summary>The size of everything, from 1 to 2.</summary>
    public double Scale { get => field; init => field = Math.Clamp(value, SmallestScale, LargestScale); } = 1;
}

/// <summary>The colours and sizes everything is drawn with, by their names. Names of its own may stand in a theme, as
/// <c>dialogue.answer</c>; the ones of the window itself are in <see cref="Ink"/> and <see cref="Size"/>.</summary>
public sealed class Theme
{
    /// <summary>What a ground takes on at a tint of 100: so much of its lightness goes, and so much of the accent's colour
    /// comes. Among dark grounds the lighter ones, which are cards, buttons and what the pointer is on, take on far more of it than those
    /// behind them; among light ones all take on the same.</summary>
    private const float MostDarkening = 0.07f, MostChroma = 0.047f, ChromaOfBlack = 0.28f, ChromaByLightness = 15, ChromaOfLight = 0.83f;
    private const double WholeTint = 100;
    /// <summary>What words need on their ground, and what they have with high contrast.</summary>
    private const float ReadableContrast = 4.5f, HighContrast = 7;
    private const string BuiltInFile = "Fluxion.Workbench.dark.json";

    private static ThemeFile? _builtIn;
    private readonly Dictionary<string, Color> _colours = [];
    private readonly Dictionary<string, double> _sizes = [];

    private Theme(IReadOnlyList<ThemeFile> files, ThemeChoices choices)
    {
        Choices = choices;
        Accent = choices.Accent ?? files.Last(file => file.Accent is not null).Accent!.Value;
        Tint = Math.Clamp(choices.Tint ?? files.LastOrDefault(file => file.Tint is not null)?.Tint ?? 0, 0, WholeTint);
        // A colour that goes with the accent goes with that of the file it is from.
        var madeFor = new Dictionary<string, Color>();
        var fileAccent = Accent;
        foreach (var file in files)
        {
            fileAccent = file.Accent ?? fileAccent;
            foreach (var (name, colour) in file.Colours) (_colours[name], madeFor[name]) = (colour, fileAccent);
            foreach (var (name, size) in file.Sizes) _sizes[name] = size;
        }
        foreach (var file in files)
            if (file.Rooms.TryGetValue(choices.Room, out var room))
                foreach (var (name, size) in room) _sizes[name] = size;
        if (choices.Corner is { } corner) _sizes[Size.Corner] = corner;
        if ((choices.HighContrast ? true : choices.Edges) is { } edges) _sizes[Size.FieldEdge] = edges ? 1 : 0;
        var isLight = IsLight;
        foreach (var name in files.SelectMany(file => file.Tinted).Distinct())
            if (_colours.TryGetValue(name, out var ground)) _colours[name] = Tinted(ground, Accent, Tint / WholeTint, isLight);
        foreach (var name in files.SelectMany(file => file.WithAccent).Distinct())
            if (_colours.TryGetValue(name, out var beside)) _colours[name] = Turned(beside, madeFor[name], Accent);
        foreach (var name in (ReadOnlySpan<string>)[Ink.Picked, Ink.PickedHover]) _colours[name] = GroundFor(this[Ink.Quiet], this[name], isLight);
        _colours[Ink.Accent] = Accent;
        _colours[Ink.OnAccent] = Readable(this[Ink.OnAccent], [Accent], isLight);
        // The accent as words: itself where that is readable on all grounds words stand on.
        ReadOnlySpan<Color> grounds = [this[Ink.Panel], this[Ink.Raised], this[Ink.Menu], this[Ink.Window]];
        _colours[Ink.AccentText] = Readable(Accent, grounds, isLight);
        foreach (var name in Ink.OfCode) _colours[name] = Readable(this[name], [this[Ink.Field]], isLight, choices.HighContrast ? HighContrast : ReadableContrast);
        if (!choices.HighContrast) return;
        _sizes[Size.PanelEdge] = 1;
        foreach (var name in (ReadOnlySpan<string>)[Ink.Text, Ink.Quiet, Ink.AccentText]) _colours[name] = Readable(this[name], grounds, isLight, HighContrast);
        foreach (var name in (ReadOnlySpan<string>)[Ink.Off, Ink.Edge, Ink.Line]) _colours[name] = Readable(this[name], grounds, isLight);
    }

    public ThemeChoices Choices { get; }
    public Color Accent { get; }
    public double Tint { get; }
    /// <summary>Its words are darker than its panels.</summary>
    public bool IsLight => OkLab.Of(this[Ink.Text]).Lightness < OkLab.Of(this[Ink.Panel]).Lightness;
    public IReadOnlyDictionary<string, Color> Colours => _colours;

    /// <summary>A colour by its name; that of the text for a name the theme does not know, so that nothing is unseen.</summary>
    public Color this[string name] => _colours.TryGetValue(name, out var colour) ? colour : _colours.GetValueOrDefault(Ink.Text, Color.White);

    public Color Of(string name, Color otherwise) => _colours.GetValueOrDefault(name, otherwise);

    /// <summary>A size in whole pixels at the chosen scale; 0 for a name the theme does not know.</summary>
    public int Pixels(string size) => Pixels(_sizes.GetValueOrDefault(size));

    /// <summary>A length given at 100 %, in whole pixels at the chosen scale; nothing thinner than one.</summary>
    public int Pixels(double at100) => at100 <= 0 ? 0 : Math.Max(1, (int)Math.Round(at100 * Choices.Scale));

    /// <summary>A size as the theme has it, before the scale.</summary>
    public double SizeOf(string size) => _sizes.GetValueOrDefault(size);

    /// <summary>The look the program brings in itself.</summary>
    public static ThemeFile BuiltIn
    {
        get
        {
            if (_builtIn is not null) return _builtIn;
            using var stream = typeof(Theme).Assembly.GetManifestResourceStream(BuiltInFile)!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return _builtIn = ThemeFile.Parse(reader.ReadToEnd());
        }
    }

    /// <summary>Makes a theme with all it stands on. Under the last one is always the built-in look, so that every name of the
    /// window has a colour.</summary>
    /// <param name="find">A theme's file by its id; null where there is none, and the built-in one does for it.</param>
    public static Theme Of(string id, Func<string, ThemeFile?> find, ThemeChoices? choices = null)
    {
        var files = new List<ThemeFile>();
        var seen = new HashSet<string>();
        for (var next = id; next is not null && seen.Add(next) && find(next) is { } file; next = file.Base) files.Insert(0, file);
        files.Insert(0, BuiltIn);
        return new(files, choices ?? new());
    }

    public static Theme Of(ThemeFile file, ThemeChoices? choices = null) => new([BuiltIn, file], choices ?? new());

    /// <summary>A ground with some of the accent's colour in it. Words on it are read as well as before.</summary>
    /// <param name="tint">From 0 to 1.</param>
    /// <param name="isLight">Dark words stand on it, which would lose if it went darker: it keeps its lightness.</param>
    public static Color Tinted(Color ground, Color accent, double tint, bool isLight = false)
    {
        var (grey, colour) = (OkLab.Of(ground), OkLab.Of(accent));
        // A grey accent has no hue to give.
        var most = Math.Min(MostChroma, colour.Chroma);
        var share = isLight ? ChromaOfLight : MathF.Min(1, ChromaOfBlack + ChromaByLightness * MathF.Pow(grey.Lightness, 3));
        var chroma = most * share * (float)tint;
        return new OkLab(grey.Lightness * (isLight ? 1 : 1 - MostDarkening * (float)tint), chroma, colour.Hue).ToColor().WithAlpha(ground.A);
    }

    /// <summary>A colour made beside one accent, beside another: as light as it was, and turned as far.</summary>
    private static Color Turned(Color colour, Color from, Color to)
    {
        if (from == to) return colour;
        var (own, before, after) = (OkLab.Of(colour), OkLab.Of(from), OkLab.Of(to));
        var strength = before.Chroma > 0 ? Math.Min(1, after.Chroma / before.Chroma) : 0;
        return new OkLab(own.Lightness, own.Chroma * strength, own.Hue + after.Hue - before.Hue).ToColor().WithAlpha(colour.A);
    }

    /// <summary>A ground, taken away from the words on it only as far as they need.</summary>
    private static Color GroundFor(Color words, Color ground, bool isLight)
    {
        const float Step = 0.01f;
        while (OkLab.Contrast(words, ground) < ReadableContrast)
        {
            var own = OkLab.Of(ground);
            if (own.Lightness is <= Step or >= 1 - Step) break;
            ground = new OkLab(own.Lightness + (isLight ? Step : -Step), own.Chroma, own.Hue).ToColor().WithAlpha(ground.A);
        }
        return ground;
    }

    /// <summary>A colour for words, made lighter or darker only as far as they need on all of these grounds.</summary>
    /// <param name="contrast">How well they are to be read, as <see cref="OkLab.Contrast"/> counts.</param>
    public static Color Readable(Color words, ReadOnlySpan<Color> grounds, bool isLight = false, float contrast = ReadableContrast)
    {
        const float Step = 0.01f;
        static float Worst(Color colour, ReadOnlySpan<Color> grounds)
        {
            var worst = float.MaxValue;
            foreach (var ground in grounds) worst = MathF.Min(worst, OkLab.Contrast(colour, ground));
            return worst;
        }
        if (Worst(words, grounds) >= contrast) return words;
        // Both ways are tried, as light words may be needed on a dark accent, and the nearer one that is enough is taken.
        var own = OkLab.Of(words);
        var steps = (int)(1 / Step);
        for (var step = 1; step <= steps; step++)
            foreach (var way in isLight ? (ReadOnlySpan<int>)[-1, 1] : [1, -1])
            {
                var lightness = own.Lightness + way * step * Step;
                if (lightness is < 0 or > 1) continue;
                var tried = new OkLab(lightness, own.Chroma * Math.Clamp(1 - step * Step, 0, 1), own.Hue).ToColor();
                if (Worst(tried, grounds) >= contrast) return tried;
            }
        return Worst(Color.White, grounds) > Worst(Color.Black, grounds) ? Color.White : Color.Black;
    }

    /// <summary>The meanings a colour is easily taken for, as <c>fault</c>, for the page where an accent is chosen.</summary>
    public IReadOnlyList<string> MixedUpWith(Color accent)
    {
        const float EasilyMixedUp = 0.1f;
        return [.. Ink.Meanings.Where(name => OkLab.Distance(accent, this[name]) < EasilyMixedUp)];
    }
}

/// <summary>The names of the colours the window itself uses. Each has one meaning everywhere.</summary>
public static class Ink
{
    // What everything stands on, from the back to the front.
    public const string Window = "window", Panel = "panel", Menu = "menu", Raised = "raised", Hover = "hover", Pressed = "pressed", Field = "field", Around = "around", Line = "line";
    public const string Picked = "picked", PickedHover = "picked.hover", PickedAway = "picked.away";
    public const string Text = "text", Quiet = "quiet", Off = "off", Edge = "edge";
    public const string Accent = "accent", AccentText = "accent.text", OnAccent = "accent.on";
    // What is said of a thing. None of them stands without its sign or word.
    public const string Done = "done", Warning = "warning", Fault = "fault", Prefab = "prefab", Copy = "copy", Folder = "folder";
    public const string X = "x", Y = "y", Z = "z", W = "w";
    /// <summary>Under words that stand over a picture.</summary>
    public const string Plate = "plate";
    /// <summary>Under the compass of a view, which is seen through it.</summary>
    public const string Compass = "compass";
    /// <summary>What a model that shows the directions of the world is made of, and the words on it.</summary>
    public const string CompassBody = "compass.body", CompassWord = "compass.word";
    public const string Shadow = "shadow";

    // The words of code by what they are: those of the language, types, what the engine gives, functions, numbers, texts, hints and what is only said to people.
    public const string CodeWord = "code.word", CodeType = "code.type", CodeName = "code.name", CodeCall = "code.call", CodeNumber = "code.number", CodeText = "code.text", CodeHint = "code.hint", CodeRemark = "code.remark";

    internal static readonly string[] OfCode = [CodeWord, CodeType, CodeName, CodeCall, CodeNumber, CodeText, CodeHint, CodeRemark];
    internal static readonly string[] Meanings = [Done, Warning, Fault, Prefab, Copy];
}

/// <summary>The names of the sizes the window itself uses.</summary>
public static class Size
{
    public const string Row = "row", TitleBar = "titlebar", ToolBar = "toolbar", Status = "status", Tab = "tab";
    public const string Text = "text", SmallText = "text.small", HeadText = "text.head";
    /// <summary>How heavy words are drawn: 1 as their outlines are, more for bright words on a dark ground, which look thinner.</summary>
    public const string LetterWeight = "text.weight";
    public const string Icon = "icon", ToolIcon = "icon.tool", Indent = "indent", Corner = "corner", SmallCorner = "corner.small";
    /// <summary>The edge round fields, buttons and cards; none where it is 0.</summary>
    public const string FieldEdge = "field.edge";
    /// <summary>The edge round panels, for themes where they are of one colour with the window; none where it is 0.</summary>
    public const string PanelEdge = "panel.edge";
    public const string Gap = "gap", CardGap = "gap.card", Margin = "margin", PickedEdge = "picked.edge", Divider = "divider", ScrollBar = "scrollbar";
}
