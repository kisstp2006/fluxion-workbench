// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.SceneText;

namespace Fluxion.Editor.Api;

/// <summary>Names that no other thing beside one has.</summary>
public static class FreeNames
{
    /// <summary>Gives a thing the next number behind its name where another beside it is called so already: "Star 6" after "Star 5".</summary>
    public static void GiveFreeName(this ISceneEdit edit, SceneFile file, Guid entity)
    {
        if (file.Find(entity) is not { Name: { Length: > 0 } name } text) return;
        var taken = file.Entities.Where(other => other.Parent == text.Parent && other.Key != entity).Select(other => other.Name).ToHashSet();
        if (!taken.Contains(name)) return;
        var digits = name.Length - name.AsSpan().TrimEnd("0123456789").Length;
        var stem = name[..^digits].TrimEnd();
        var number = int.TryParse(name.AsSpan(name.Length - digits), NumberStyles.None, CultureInfo.InvariantCulture, out var last) ? last : 1;
        do number++;
        while (taken.Contains($"{stem} {number}"));
        edit.Set(entity, "name", SceneJson.Text($"{stem} {number}"));
    }
}
