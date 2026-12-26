// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;

namespace Fluxion.Editor.Api;

/// <summary>The words of the shaders' language itself, whatever kind of shader they are in.</summary>
public static class ShaderLanguage
{
    /// <summary>What begins a declaration or says how a stage goes on.</summary>
    public static IReadOnlySet<string> Words { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "attribute", "varying", "uniform", "const", "private", "struct", "vertex", "fragment", "if", "else", "for", "while", "return", "discard", "true", "false",
    };

    public static IReadOnlySet<string> Types { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "void", "bool", "int", "float", "vec2", "vec3", "vec4", "mat2", "mat3", "mat4", "uint", "ivec2", "ivec3", "ivec4", "uvec2", "uvec3", "uvec4",
        "texture2d", "texture3d", "texture2d_array", "texture_cube",
    };

    /// <summary>The functions that shaders of a game are written with, each by its whole first line. Those of one number take vectors too, and are done to each of their
    /// numbers.</summary>
    public static IReadOnlyList<(string Name, string Line)> Functions { get; } =
    [
        ("sample", "vec4 sample(texture2d picture, vec2 place)"), ("sample_level", "vec4 sample_level(texture2d picture, vec2 place, float level)"),
        ("texture_size", "ivec2 texture_size(texture2d picture, int level)"),
        ("mix", "float mix(float from, float to, float part)"), ("smoothstep", "float smoothstep(float from, float to, float value)"), ("step", "float step(float edge, float value)"),
        ("clamp", "float clamp(float value, float least, float most)"), ("saturate", "float saturate(float value)"), ("min", "float min(float one, float other)"),
        ("max", "float max(float one, float other)"), ("abs", "float abs(float value)"), ("sign", "float sign(float value)"), ("floor", "float floor(float value)"),
        ("ceil", "float ceil(float value)"), ("fract", "float fract(float value)"), ("mod", "float mod(float value, float by)"),
        ("sin", "float sin(float angle)"), ("cos", "float cos(float angle)"), ("tan", "float tan(float angle)"), ("atan2", "float atan2(float y, float x)"),
        ("pow", "float pow(float value, float power)"), ("sqrt", "float sqrt(float value)"), ("exp", "float exp(float value)"), ("log", "float log(float value)"),
        ("length", "float length(vec3 way)"), ("distance", "float distance(vec3 from, vec3 to)"), ("normalize", "vec3 normalize(vec3 way)"), ("dot", "float dot(vec3 one, vec3 other)"),
        ("cross", "vec3 cross(vec3 one, vec3 other)"), ("reflect", "vec3 reflect(vec3 way, vec3 normal)"),
    ];
}

/// <summary>The colours of a shader's text: the language's words, its types, what the engine gives, calls, numbers, and what is only said to people.</summary>
public sealed class ShaderInks(ShaderFileKind kind) : CodeInks
{
    /// <summary>What a line can leave open for the next.</summary>
    private const int InRemark = 1, InHint = 2;
    private const string RemarkOpens = "/*", RemarkCloses = "*/", LineRemark = "//", HintOpens = "[[", HintCloses = "]]";

    private readonly HashSet<string> _given = [.. kind.Words.Select(static word => word.Name)];

    public override int Paint(string line, int state, List<CodeRun> runs)
    {
        var at = 0;
        if ((state & InRemark) != 0 && !EndRemark(from: 0, search: 0)) return state;
        if (line.AsSpan(at).TrimStart().StartsWith('#'))
        {
            runs.Add(new(at, line.Length - at, Ink.CodeHint));
            return state;
        }
        while (at < line.Length)
        {
            var letter = line[at];
            if (Is(LineRemark))
            {
                runs.Add(new(at, line.Length - at, Ink.CodeRemark));
                break;
            }
            if (Is(RemarkOpens))
            {
                if (!EndRemark(at, at + RemarkOpens.Length)) return state | InRemark;
            }
            else if (Is(HintOpens) || (state & InHint) != 0 && Is(HintCloses))
            {
                state ^= InHint;
                Add(HintOpens.Length, Ink.CodeHint);
            }
            else if (letter == '"') Add(line.IndexOf('"', at + 1) is > 0 and var end ? end + 1 - at : line.Length - at, Ink.CodeText);
            else if (char.IsAsciiDigit(letter) || letter == '.' && at + 1 < line.Length && char.IsAsciiDigit(line[at + 1])) Add(NumberFrom(line, at), Ink.CodeNumber);
            else if (IsOfName(letter)) AddWord();
            else at++;
        }
        return state;

        bool Is(string mark) => string.CompareOrdinal(line, at, mark, 0, mark.Length) == 0;

        void Add(int length, string ink)
        {
            runs.Add(new(at, length, ink));
            at += length;
        }

        // Whether it ends in this line; else all the rest is one.
        bool EndRemark(int from, int search)
        {
            var end = line.IndexOf(RemarkCloses, search, StringComparison.Ordinal);
            at = end < 0 ? line.Length : end + RemarkCloses.Length;
            if (at > from) runs.Add(new(from, at - from, Ink.CodeRemark));
            if (end < 0) return false;
            state &= ~InRemark;
            return true;
        }

        void AddWord()
        {
            var end = at + 1;
            while (end < line.Length && (IsOfName(line[end]) || char.IsAsciiDigit(line[end]))) end++;
            var (word, isPart) = (line[at..end], at > 0 && line[at - 1] == '.');
            // What stands behind a point is a part of something, whatever it is called.
            var ink = (state & InHint) != 0 ? Ink.CodeHint : isPart ? null : ShaderLanguage.Words.Contains(word) ? Ink.CodeWord : ShaderLanguage.Types.Contains(word) ? Ink.CodeType
                : _given.Contains(word) ? Ink.CodeName : line.AsSpan(end).TrimStart().StartsWith('(') ? Ink.CodeCall : null;
            if (ink is null) at = end;
            else Add(end - at, ink);
        }
    }

    private static bool IsOfName(char letter) => char.IsAsciiLetter(letter) || letter == '_';

    /// <summary>How many letters a number has: digits with a point, and what comes after an <c>e</c>, <c>u</c> or <c>f</c>.</summary>
    private static int NumberFrom(string line, int from)
    {
        var at = from;
        while (at < line.Length && (char.IsAsciiLetterOrDigit(line[at]) || line[at] == '.' || line[at] is '+' or '-' && line[at - 1] is 'e' or 'E')) at++;
        return at - from;
    }
}
