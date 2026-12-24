// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Interface;

/// <summary>What is carried from one place of the program to another. There is one for all windows and panels: any of them
/// may take it by its type.</summary>
public sealed class DragDrop
{
    /// <summary>What is carried; null while nothing is.</summary>
    public object? Payload { get; private set; }
    /// <summary>What it is called beside the pointer.</summary>
    public string Label { get; private set; } = "";
    public string? Icon { get; private set; }
    /// <summary>Whether something below the pointer takes it, as was found in the last frame.</summary>
    public bool IsTaken { get; internal set; }

    public void Start(object payload, string label, string? icon = null) => (Payload, Label, Icon, IsTaken) = (payload, label, icon, false);

    /// <summary>Lets go of it. True where something was carried.</summary>
    public bool Cancel()
    {
        if (Payload is null) return false;
        (Payload, IsTaken) = (null, false);
        return true;
    }
}
