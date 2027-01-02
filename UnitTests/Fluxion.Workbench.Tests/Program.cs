// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Workbench.Tests;

// All tests, or those whose name is given.
(string Name, Action Run)[] tests =
[
    ("docking", DockTests.Run), ("arrangement", ArrangementTests.Run), ("commands", CommandTests.Run), ("keys", KeyTests.Run), ("settings", SettingTests.Run), ("themes", ThemeTests.Run), ("data", DataTests.Run), ("fields", FieldTests.Run), ("texts", TextTests.Run), ("joined steps", JoinedTests.Run), ("code", CodeTests.Run), ("plain texts", PlainTextTests.Run), ("rows", RowTests.Run), ("fitting", FittingTests.Run), ("shared ids", SharedIdTests.Run), ("own drawing", OwnDrawingTests.Run), ("drawn sounds", WaveTests.Run), ("graphs", GraphTests.Run), ("pages of graphs", GraphPageTests.Run), ("curve maths", CurveMathTests.Run), ("curves", CurveTests.Run), ("rows of keys", KeyLaneTests.Run), ("shell", ShellTests.Run), ("given input", GivenInputTests.Run), ("pages of settings", SettingsPageTests.Run), ("plugin faults", PluginFaultTests.Run), ("plugin ways", PluginWaysTests.Run), ("the bar below the title", BannerTests.Run), ("pages of text", MarkdownTests.IsRead), ("drawn pages of text", MarkdownTests.IsDrawn), ("pointing at things", PointingTests.Run), ("own tabs", OwnTabTests.Run), ("problems of a plugin", ProblemTellerTests.Run), ("times", TimeTests.Run), ("unused-memory", UnusedMemoryTests.Run), ("shell faults", ShellFaultTests.Run),
];
var failed = 0;
foreach (var (name, run) in tests.Where(test => args.Length == 0 || args.Contains(test.Name)))
{
    var clock = Stopwatch.StartNew();
    try
    {
        run();
        Console.WriteLine($"{name}: good, {clock.ElapsedMilliseconds} ms");
    }
    catch (Exception error)
    {
        failed++;
        Console.WriteLine($"{name}: FAILED: {error}");
    }
}
return failed;
