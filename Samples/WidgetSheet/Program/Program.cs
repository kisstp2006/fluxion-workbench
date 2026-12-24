// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Plugins.Kernel;
using Fluxion.Platform;
using Fluxion.Workbench;
using Fluxion.Workbench.Commands;

// dotnet run -c Release                                             the window
// dotnet run -c Release -- --picture sheet.png --size 1920x1080 --scale 2      a picture of it, and the end
//   --page settings     begins with the settings
//   --theme fluxion.light --language hu
string? Value(string name) => Array.IndexOf(args, "--" + name) is >= 0 and var at && at + 1 < args.Length ? args[at + 1] : null;

var size = (Value("size") ?? "1600x900").Split('x');
var picture = Value("picture");
var scale = float.Parse(Value("scale") ?? "0", CultureInfo.InvariantCulture);
var pixelsToUnit = scale > 0 ? scale : 1;
var folder = Path.Combine(Path.GetTempPath(), "fluxion-widget-sheet");
if (picture is not null && Directory.Exists(folder)) Directory.Delete(folder, recursive: true);

using var shell = new Shell(new ShellOptions
{
    Title = "Widget sheet",
    UserFolder = folder,
    Layout = "sheet.layout",
    Width = (int)(int.Parse(size[0], CultureInfo.InvariantCulture) / pixelsToUnit),
    Height = (int)(int.Parse(size[1], CultureInfo.InvariantCulture) / pixelsToUnit),
    Scale = scale,
    Offscreen = picture is not null,
    Software = args.Contains("--software"),
    Plugins = new PluginHostOptions { Language = Value("language") ?? "en", Folders = [new PluginFolder(Path.Combine(AppContext.BaseDirectory, "Plugins"), FromSource: false, Ours: true)] },
});
shell.Subtitle = "Every widget";
if (Value("theme") is { } theme) shell.Settings.Of<string>("fluxion.look.theme").Set(theme);
if (Value("page") is { } page) shell.Commands.Run("fluxion.shell." + page);
foreach (var problem in shell.Plugins.Problems) Console.Error.WriteLine($"{problem.PluginId}, {problem.Doing}: {problem.Fault.Message}");
if (picture is null)
{
    // --for 5 closes the window after five seconds and tells how much it drew.
    using var end = double.TryParse(Value("for"), CultureInfo.InvariantCulture, out var seconds) ? new Timer(_ => shell.Post(shell.Close), null, TimeSpan.FromSeconds(seconds), Timeout.InfiniteTimeSpan) : null;
    shell.Run();
    if (end is not null) Console.WriteLine($"{shell.FramesDrawn} frames in {seconds} s, {Environment.CpuUsage.TotalTime.TotalSeconds:0.00} s of the processor");
    return;
}
// The second frame knows how large everything of the first one was.
shell.Frame();
shell.Frame();
// --do "press 100,40; type hello; key Enter; right 60,200; move 90,90": as if a person did it.
foreach (var step in (Value("do") ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
{
    var (what, with) = (step.Split(' ')[0], step[(step.IndexOf(' ') + 1)..]);
    if (what is "press" or "right" or "move" or "hold")
    {
        var place = with.Split(',');
        shell.PointerMoved(float.Parse(place[0], CultureInfo.InvariantCulture), float.Parse(place[1], CultureInfo.InvariantCulture));
        var button = what == "right" ? MouseButton.Right : MouseButton.Left;
        if (what != "move") shell.PointerButton(button, true);
        shell.Frame();
        if (what is "press" or "right") shell.PointerButton(button, false);
    }
    else if (what == "type") foreach (var letter in with) shell.Typed(letter.ToString());
    else if (what == "run") shell.Commands.Run(with);
    else if (Chord.TryParse(with, out var chord)) shell.KeyTurned(chord.Key, KeyAction.Press, chord.Held);
    shell.Frame();
    shell.Frame();
}
shell.SavePicture(picture);
Console.WriteLine($"{picture}: laid out and drawn in {shell.LastFrameSeconds * 1000:0.0} ms");
