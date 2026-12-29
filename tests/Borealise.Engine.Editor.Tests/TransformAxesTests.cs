// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Tests;

public sealed class TransformAxesTests
{
    [Fact]
    public void AnObjectIsFlat_UntilSomethingLeavesThePlane()
    {
        var t = new Scene().CreateGameObject("Player").Transform;
        Assert.True(TransformAxes.IsFlat(t));
        (t.LocalPosition, t.LocalScale) = (new Vector3(3f, -2f, 0f), new Vector3(2f, 0.5f, 1f));
        foreach (var turn in new[] { 0f, 30f, 90f, 180f, 270f, -45f, 359f })
        {
            t.LocalEulerAngles = new Vector3(0f, 0f, turn);
            Assert.True(TransformAxes.IsFlat(t), $"{turn}: {t.LocalEulerAngles}");
        }

        t.LocalEulerAngles = new Vector3(0f, 180f, 0f); // mirrored by a turn
        Assert.False(TransformAxes.IsFlat(t));
        t.LocalEulerAngles = Vector3.Zero;
        t.LocalPosition = new Vector3(0f, 0f, 0.1f);
        Assert.False(TransformAxes.IsFlat(t));
        t.LocalPosition = Vector3.Zero;
        t.LocalScale = new Vector3(1f, 1f, 2f);
        Assert.False(TransformAxes.IsFlat(t));
    }
}
