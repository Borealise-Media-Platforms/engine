// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Services;

public static class TransformAxes
{
    /// <summary>Whether an object lies in the plane of a 2D game: no depth, turned only in the plane, not scaled into the depth. What a 2D project then leaves out of Properties changes nothing.</summary>
    public static bool IsFlat(Transform transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        var turn = transform.LocalEulerAngles;
        return transform.LocalPosition.Z == 0f && transform.LocalScale.Z == 1f && Straight(turn.X) && Straight(turn.Y);
    }

    private static bool Straight(float degrees) => MathF.Abs(MathF.IEEERemainder(degrees, 360f)) < 0.001f; // a turn comes back from a quaternion
}
