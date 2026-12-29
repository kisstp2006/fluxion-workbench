// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>The least and the most that a sound comes to during a stretch of its time, each from -1 to 1.</summary>
public readonly record struct WaveStretch(float Least, float Most);

/// <summary>How loud a sound is along its time, as far as it was read by now: a long one is there little by little. Any thread may look at it.</summary>
public interface IWaveform
{
    /// <summary>How long the sound is; 0 until that is known.</summary>
    double Seconds { get; }
    /// <summary>The second that it was read to. What comes after it is as silence.</summary>
    double KnownTo { get; }
    /// <summary>All of it was read, or it cannot be.</summary>
    bool IsWhole { get; }
    /// <summary>Why it cannot be read; null for a good one.</summary>
    string? Fault { get; }
    int Channels { get; }
    /// <summary>The samples of a second.</summary>
    int SampleRate { get; }

    /// <summary>Tells how loud it is in stretches of equal length that follow each other, with all of its channels together.</summary>
    /// <param name="from">Where the first begins, in seconds. Before the start and past the end there is silence.</param>
    /// <param name="each">How long each is.</param>
    void Look(double from, double each, Span<WaveStretch> into);
}

/// <summary>Knows how loud the sounds of files are along their time. Each is read beside the window when it is first asked for, and again when its file is another. Service.
/// <code>
/// if (editor.FindService&lt;IWaveforms&gt;()?.Of(file) is { } wave) wave.Draw(pass, box, from: 0, to: wave.Seconds, color);
/// </code></summary>
/// <remarks>On the window's thread. Ask for it each time that it is drawn: what nobody asked for in a while may be let go of, and is read again when it is asked for.</remarks>
public interface IWaveforms
{
    /// <summary>What is known of a sound by now. When there is more the window is drawn again.</summary>
    /// <param name="file">Whole.</param>
    IWaveform Of(string file);

    /// <summary>More is known of a file, for who works something out of it: its whole path.</summary>
    event Action<string>? Changed;
}

public static class Waves
{
    /// <summary>How wide a bar is, and how far it is to the next one, in units of the window.</summary>
    private const float Bar = 2, Step = 3;
    /// <summary>What is silent is seen as a thin line.</summary>
    private const float LeastHeight = 1;

    /// <summary>Draws a stretch of a sound over a box, as upright bars about its middle. They stand still on the sound while the box is moved.</summary>
    /// <param name="from">The second of the sound at the left edge; one before its start leaves the box empty there.</param>
    /// <param name="to">That at the right edge.</param>
    /// <param name="loops">Past its end the sound begins anew.</param>
    public static void Draw(this IWaveform wave, OwnPass pass, in Box box, double from, double to, Color color, bool loops = false)
    {
        if (wave.Seconds <= 0 || to <= from || box.Width <= 0) return;
        // Only what is in sight is drawn, however long the sound is.
        var (first, last) = (Math.Max((int)MathF.Floor(-box.X / Step), 0), (int)MathF.Floor((MathF.Min(box.Width, pass.Size.X - box.X) - Bar) / Step));
        if (last < first) return;
        var each = (to - from) / box.Width * Step;
        const int MostAtOnce = 256;
        Span<WaveStretch> stretches = stackalloc WaveStretch[MostAtOnce];
        var (middle, half) = (box.Y + box.Height / 2, box.Height / 2);
        for (var bar = first; bar <= last;)
        {
            var begins = from + bar * each;
            var count = Math.Min(last - bar + 1, MostAtOnce);
            if (loops)
            {
                // Up to where the sound begins anew.
                begins %= wave.Seconds;
                count = Math.Clamp((int)Math.Ceiling((wave.Seconds - begins) / each), 1, count);
            }
            var some = stretches[..count];
            wave.Look(begins, each, some);
            for (var index = 0; index < count; index++, bar++)
            {
                if (begins + index * each is var at && (at < 0 || at >= wave.KnownTo)) continue;
                var (top, bottom) = (some[index].Most * half, some[index].Least * half);
                var height = MathF.Max(top - bottom, LeastHeight);
                pass.Fill(new Box { X = box.X + bar * Step, Y = middle - (top + bottom) / 2 - height / 2, Width = Bar, Height = height }, color);
            }
        }
    }
}

/// <summary>A sound that is to be heard in the editor.</summary>
/// <param name="File">Whole.</param>
public sealed record SoundToHear(string File)
{
    /// <summary>How far into it it begins, in seconds.</summary>
    public double From { get; init; }
    /// <summary>0 plays it as loud as it is; -6 about half as loud.</summary>
    public double VolumeDb { get; init; }
    /// <summary>Above 1 faster and higher: 2 is an octave up at twice the speed.</summary>
    public double Pitch { get; init; } = 1;
    /// <summary>From its start again at its end, until it is stopped.</summary>
    public bool Loops { get; init; }
    /// <summary>The bus of the project that it goes to, with whose loudness it is heard; empty for the master.</summary>
    public string Bus { get; init; } = "";
    /// <summary>It goes along with something that is seen. What passes until it can be heard, as while its file is read, is then left out of it, and not heard later.</summary>
    public bool KeepsPace { get; init; }
}

/// <summary>A sound that was begun.</summary>
public interface IHeardSound
{
    SoundToHear Sound { get; }
    /// <summary>False once it came to its end or was stopped, and for one that cannot be read.</summary>
    bool IsPlaying { get; }
    /// <summary>How far into it it is, in seconds.</summary>
    double Position { get; }
    void Seek(double to);
    /// <summary>As <see cref="SoundToHear.VolumeDb"/>.</summary>
    double VolumeDb { get; set; }
    /// <summary>As <see cref="SoundToHear.Pitch"/>.</summary>
    double Pitch { get; set; }
    void Stop();
}

/// <summary>Has sounds heard in the editor itself, with no game that runs: by a device of its own, that is there while something is heard. A computer without one stays silent and is no
/// fault. Service.
/// <code>
/// var heard = editor.FindService&lt;IHearing&gt;()?.Play(new(file) { VolumeDb = -6 });
/// …
/// heard?.Stop();
/// </code></summary>
/// <remarks>On the window's thread.</remarks>
public interface IHearing
{
    /// <summary>Begins a sound, beside those that are heard. One that cannot be read is told among the problems, and does not play.</summary>
    IHeardSound Play(SoundToHear sound);

    /// <summary>Reads a sound ahead, so that it is heard at once when it is played in the next seconds.</summary>
    /// <param name="file">Whole.</param>
    void Prepare(string file);

    /// <summary>The sounds that play now.</summary>
    IReadOnlyList<IHeardSound> Playing { get; }

    /// <summary>A sound began, or it ended.</summary>
    event Action? Changed;
}
