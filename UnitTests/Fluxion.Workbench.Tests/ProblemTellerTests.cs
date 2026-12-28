// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Editor.Api;
using Severity = Fluxion.Editor.Api.Severity;

namespace Fluxion.Workbench.Tests;

/// <summary>What a plugin found stands in the list of problems for as long as the plugin runs.</summary>
static class ProblemTellerTests
{
    private const string Files = "toy/files", Names = "toy/names";

    private sealed class ProblemList : IProblems
    {
        private readonly Dictionary<string, IReadOnlyList<Problem>> _byFinder = [];
        public IReadOnlyList<Problem> All => [.. _byFinder.Values.SelectMany(static problems => problems)];
        public void Set(string finder, params IReadOnlyList<Problem> problems) => _byFinder[finder] = problems;
        public event Action? Changed { add { } remove { } }
    }

    public static void Run() => Check.InFolder(folder =>
    {
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 300, Height = 200, UserFolder = folder });
        var (list, problem) = (new ProblemList(), new Problem(Severity.Fault, "It is wrong."));
        shell.Editor.Add("service", "problems", list);
        var teller = new ProblemTeller(shell.Editor, shell);
        teller.Set(Files, problem);
        teller.Set(Names, problem);
        Check.Same(list.All.Count, 0, "it is told at the next turn");
        shell.Turn();
        Check.Same(list.All.Count, 2);

        // A finder that goes takes back what it said, and the teller of its plugin goes right after it.
        teller.Set(Files);
        teller.Dispose();
        Check.Same(list.All.Count, 0, "nothing stays of a plugin that goes");
        shell.Turn();
        Check.Same(list.All.Count, 0, "nor comes again");
    });
}
