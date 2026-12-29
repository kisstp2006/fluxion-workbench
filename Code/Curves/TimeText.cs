// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.Workbench.Curves;

/// <summary>A time as a person reads and types it: minutes, seconds, and the frames of a second behind the point, "0:04.20".</summary>
public static class TimeText
{
    private const int SecondsOfMinute = 60, MinutesOfHour = 60, SecondsOfHour = SecondsOfMinute * MinutesOfHour;

    /// <summary>The whole frames that a second is told by; 24 of 23.976.</summary>
    internal static long FramesOf(float rate) => Math.Max(1, (long)MathF.Round(rate));

    /// <param name="rate">The frames of a second; 0 where the parts of a second are told as a decimal number.</param>
    /// <param name="places">How many digits that has.</param>
    public static string Of(double seconds, float rate, int places = 2)
    {
        if (rate > 0) return OfParts((long)Math.Round(seconds * rate), FramesOf(rate), true);
        var parts = (long)Math.Pow(10, places);
        return OfParts((long)Math.Round(seconds * parts), parts, places > 0);
    }

    /// <param name="count">How many parts of a second it is.</param>
    /// <param name="ofSecond">How many of them make one.</param>
    internal static string OfParts(long count, long ofSecond, bool tellsParts)
    {
        var (sign, whole) = (count < 0 ? "-" : "", Math.Abs(count));
        var (seconds, part) = (whole / ofSecond, whole % ofSecond);
        var clock = seconds >= SecondsOfHour ? $"{seconds / SecondsOfHour}:{seconds / SecondsOfMinute % MinutesOfHour:00}:{seconds % SecondsOfMinute:00}" : $"{seconds / SecondsOfMinute}:{seconds % SecondsOfMinute:00}";
        return tellsParts ? $"{sign}{clock}.{part.ToString(CultureInfo.InvariantCulture).PadLeft((ofSecond - 1).ToString(CultureInfo.InvariantCulture).Length, '0')}" : sign + clock;
    }

    /// <summary>The seconds that were typed, as "0:04.20", "4.20" or "4", or "4,5" for four and a half; none for what is no time.</summary>
    /// <param name="rate">The frames of a second, which the digits behind the point are then; 0 where they are a decimal number.</param>
    public static double? Read(string typed, float rate)
    {
        typed = typed.Trim();
        // The frames of a second stand behind a point, as they are shown; what stands behind a comma is a part of one.
        if (typed.Contains(',')) (typed, rate) = (typed.Replace(',', '.'), 0);
        var isBefore = typed.StartsWith('-');
        if (isBefore) typed = typed[1..];
        var (point, rest) = (typed.IndexOf('.'), "");
        if (point >= 0) (typed, rest) = (typed[..point], typed[(point + 1)..]);
        var parts = typed.Split(':');
        const int MostParts = 3;
        if (parts.Length > MostParts || typed.Length == 0 && rest.Length == 0) return null;
        var seconds = 0d;
        foreach (var part in parts)
        {
            if (!Whole(part, isEmptyFine: typed.Length == 0, out var number)) return null;
            seconds = seconds * SecondsOfMinute + number;
        }
        if (rest.Length > 0)
        {
            if (!Whole(rest, false, out var number)) return null;
            seconds = rate > 0 ? (seconds * FramesOf(rate) + number) / rate : seconds + number / Math.Pow(10, rest.Length);
        }
        else if (rate > 0) seconds = seconds * FramesOf(rate) / rate;
        return isBefore ? -seconds : seconds;

        static bool Whole(string text, bool isEmptyFine, out double number)
        {
            number = 0;
            return text.Length == 0 ? isEmptyFine : double.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }
    }
}
