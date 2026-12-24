// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using Fluxion.Core.Graphics;

namespace Fluxion.Workbench.Interface;

/// <summary>The engine's icons by the names their constants have, for the cards of plugins: "folderOpen" or "FolderOpen".</summary>
public static class IconNames
{
    private static readonly Dictionary<string, string> Letters = typeof(Icons).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(static field => field.IsLiteral && field.FieldType == typeof(string)).ToDictionary(static field => field.Name, static field => (string)field.GetValue(null)!, StringComparer.OrdinalIgnoreCase);

    /// <summary>The names of all icons there are.</summary>
    public static IReadOnlyCollection<string> All => Letters.Keys;

    /// <summary>The icon's character. What is one already stays as it is, and a name nobody knows shows a question mark in a
    /// circle.</summary>
    public static string Letter(string icon) => icon.Length == 1 && icon[0] is >= Icons.First and <= Icons.Last ? icon : Letters.GetValueOrDefault(icon) ?? Icons.QuestionCircle;
}
