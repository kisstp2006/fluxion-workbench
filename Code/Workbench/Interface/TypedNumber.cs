// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.Workbench.Interface;

/// <summary>Reads a number as somebody types it: with a point or a comma, with its unit or none, or as a sum,
/// <c>2*(3+1)</c>.</summary>
public ref struct TypedNumber
{
    private const int DeepestBrackets = 32;

    private ReadOnlySpan<char> _left;
    private int _depth;

    /// <summary>Its value; null where the text is no number.</summary>
    public static double? Read(string text)
    {
        var reader = new TypedNumber { _left = text.Replace(',', '.').Replace('−', '-') };
        // What is no digit, sign or bracket at the end is the unit.
        reader._left = reader._left.TrimEnd();
        while (reader._left.Length > 0 && !char.IsAsciiDigit(reader._left[^1]) && reader._left[^1] is not ('.' or ')' or '(' or '+' or '-' or '*' or '/')) reader._left = reader._left[..^1];
        var value = reader.Sum();
        return reader._left.IsWhiteSpace() && double.IsFinite(value) ? value : null;
    }

    private double Sum()
    {
        var value = Product();
        while (true)
            if (Takes('+')) value += Product();
            else if (Takes('-')) value -= Product();
            else return value;
    }

    private double Product()
    {
        var value = Part();
        while (true)
            if (Takes('*')) value *= Part();
            else if (Takes('/')) value /= Part();
            else return value;
    }

    /// <summary>A number, a sum in brackets, or either with a sign; no number where there is none of them.</summary>
    private double Part()
    {
        if (++_depth > DeepestBrackets) return double.NaN;
        double value;
        if (Takes('-')) value = -Part();
        else if (Takes('('))
        {
            value = Sum();
            if (!Takes(')')) value = double.NaN;
        }
        else
        {
            var end = 0;
            while (end < _left.Length && (char.IsAsciiDigit(_left[end]) || _left[end] == '.')) end++;
            value = double.TryParse(_left[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN;
            _left = _left[end..];
        }
        _depth--;
        return value;
    }

    private bool Takes(char sign)
    {
        _left = _left.TrimStart();
        if (_left.Length == 0 || _left[0] != sign) return false;
        _left = _left[1..];
        return true;
    }
}
