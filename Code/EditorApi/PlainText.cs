// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>A text file as a person works in it: here each of its lines ends in <c>\n</c>, and in the file as they did there. One that nobody changed has the very
/// bytes it was read with. It never changes itself; a change gives another.</summary>
public sealed class PlainText
{
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static ReadOnlySpan<byte> Mark => [0xEF, 0xBB, 0xBF];

    private readonly bool _hasMark;
    private readonly string _newLine;
    private byte[]? _bytes;

    private PlainText(string text, bool hasMark, string newLine, byte[]? bytes = null) => (Text, _hasMark, _newLine, _bytes) = (text, hasMark, newLine, bytes);

    public string Text { get; }

    public static PlainText Empty { get; } = new("", hasMark: false, Environment.NewLine);

    public ReadOnlyMemory<byte> Bytes
    {
        get
        {
            if (_bytes is not null) return _bytes;
            var written = Strict.GetBytes(_newLine == "\n" ? Text : Text.Replace("\n", _newLine));
            return _bytes = _hasMark ? [.. Mark, .. written] : written;
        }
    }

    /// <exception cref="FormatException">It is no text in UTF-8.</exception>
    public static PlainText Read(byte[] bytes, string name)
    {
        var hasMark = bytes.AsSpan().StartsWith(Mark);
        try
        {
            var text = Strict.GetString(bytes.AsSpan(hasMark ? Mark.Length : 0));
            var newLine = text.IndexOf('\n') is var end and >= 0 ? end > 0 && text[end - 1] == '\r' ? "\r\n" : "\n" : Environment.NewLine;
            return new(text.ReplaceLineEndings("\n"), hasMark, newLine, bytes);
        }
        catch (DecoderFallbackException) { throw new FormatException($"{Path.GetFileName(name)} has letters that are not in UTF-8, in which it has to be saved"); }
    }

    /// <summary>Another text in the same file.</summary>
    public PlainText With(string text) => text == Text ? this : new(text, _hasMark, _newLine);

    public override string ToString() => Text;
}

/// <summary>The base of documents that are one file of plain text, as a shader's: the steps, saving, older versions and what is not saved are those of
/// <see cref="TextDocument{TText}"/>, and a place in it can be shown.</summary>
public abstract class PlainTextDocument : TextDocument<PlainText>, IShowsPlaces
{
    /// <param name="text">As it was read, best beside the window; null where there is no file.</param>
    protected PlainTextDocument(TextHome home, string path, string kind, PlainText? text) : base(home, path, kind)
    {
        if (text is not null) Take(Own, text);
    }

    public string Text => TextOf(Own)?.Text ?? "";

    /// <summary>Has another text, which a person wrote.</summary>
    /// <param name="stepName">What the step is called; changes of the same <see cref="CodeChange.Step"/> are one.</param>
    public void Write(string stepName, in CodeChange change)
    {
        var (text, step) = change;
        Change(stepName, draft => draft[Own] = (draft[Own] ?? PlainText.Empty).With(text), $"typed.{step}");
    }

    /// <summary>Has words put in at a place, a step of its own.</summary>
    public void PutIn(string stepName, int line, int column, string words) => Change(stepName, draft =>
    {
        var text = draft[Own] ?? PlainText.Empty;
        var at = 0;
        for (; line > 1 && text.Text.IndexOf('\n', at) is >= 0 and var end; line--) at = end + 1;
        draft[Own] = text.With(text.Text.Insert(Math.Min(at + Math.Max(column - 1, 0), text.Text.Length), words));
    });

    protected override string? FileOf(Guid part) => part == Own ? Path : null;
    protected override Guid? PartOf(string file) => file.Equals(Path, StringComparison.OrdinalIgnoreCase) ? Own : null;
    protected override PlainText ReadText(Guid part, byte[] bytes, string file) => PlainText.Read(bytes, file);
    protected override ReadOnlyMemory<byte> BytesOf(PlainText text) => text.Bytes;

    /// <summary>The place that is to be shown.</summary>
    private TextPlace? _wanted;

    public void Show(TextPlace place)
    {
        _wanted = place;
        TellChanged();
    }

    /// <summary>The place that is to be shown, once, for the page that shows it.</summary>
    public TextPlace? TakeWanted()
    {
        var wanted = _wanted;
        _wanted = null;
        return wanted;
    }
}
