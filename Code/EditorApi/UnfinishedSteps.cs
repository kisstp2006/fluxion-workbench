// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>Steps of a scene that need something more than the scene itself, as a component does whose plugin the game does not have yet.</summary>
public static class UnfinishedSteps
{
    /// <summary>Does what the last step still needs, and takes the step back where that cannot be. It is done after the step, as the scene is made anew by the engine that has the
    /// plugin, and takes no change until then.</summary>
    /// <param name="before">What stood to be taken back before the step (<see cref="ISteps.StepToUndo"/>): where that still does, nothing was done, and a step of the person's
    /// own is left alone.</param>
    /// <param name="finish">False where it could not be, which the person was told.</param>
    /// <returns>What <paramref name="finish"/> says.</returns>
    public static async Task<bool> FinishStep(this ISceneDocument scene, object? before, Func<Task<bool>> finish)
    {
        var step = scene.StepToUndo;
        if (await finish()) return true;
        // Something else may have been done meanwhile.
        if (!scene.IsGone && !Equals(step, before) && Equals(scene.StepToUndo, step)) scene.Undo();
        return false;
    }
}
