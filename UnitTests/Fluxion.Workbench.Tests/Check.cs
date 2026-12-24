// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Fluxion.Workbench.Tests;

static class Check
{
    public static readonly string Data = Path.Combine(typeof(Check).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(each => each.Key == "RepositoryRoot").Value!, "Data");

    public static void True(bool good, [CallerArgumentExpression(nameof(good))] string? what = null)
    {
        if (!good) throw new Exception("not so: " + what);
    }

    public static void Same<T>(T is_, T wanted, [CallerArgumentExpression(nameof(is_))] string? what = null)
    {
        if (!EqualityComparer<T>.Default.Equals(is_, wanted)) throw new Exception($"{what} is {is_}, and was to be {wanted}");
    }

    public static void Throws<T>(Action act) where T : Exception
    {
        try { act(); }
        catch (T) { return; }
        throw new Exception($"no {typeof(T).Name}");
    }

    /// <summary>Runs a test in a folder of its own, which is gone after it.</summary>
    public static void InFolder(Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory("workbench-").FullName;
        try { test(folder); }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
