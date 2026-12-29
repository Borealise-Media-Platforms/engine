// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.CompilerServices;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Panels;

/// <summary>How high and how far the selected character jumps.</summary>
internal sealed partial class SceneViewPanel
{
    private static readonly Color JumpColor = new(1f, 0.75f, 0.25f);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void DrawJumps(SpriteBatch batch, IReadOnlyList<GameObject> selected, float upp)
    {
        foreach (var one in selected.Take(16))
        {
            if (one.GetComponent<Walker2D>() is not { View: WalkerView2D.Side, JumpHeight: > 0f } walker || Feet(one) is not { } feet)
            {
                continue;
            }

            foreach (var (speed, alpha) in (ReadOnlySpan<(float, float)>)[(walker.WalkSpeed, 1f), (-walker.WalkSpeed, 1f), (walker.RunSpeed, 0.45f), (-walker.RunSpeed, 0.45f)])
            {
                var arc = walker.JumpArc(speed);
                for (var i = 1; i < arc.Count; i++)
                {
                    batch.DrawLine(feet + arc[i - 1], feet + arc[i], JumpColor.WithAlpha(alpha), 1.5f * upp, depth: -54f);
                }
            }

            var top = feet + new Vector2(0f, walker.JumpHeight);
            var half = new Vector2(8f * upp, 0f);
            batch.DrawLine(top - half, top + half, JumpColor, 2f * upp, depth: -54f);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Vector2? Feet(GameObject one)
    {
        if (one.GetComponent<CapsuleCollider2D>() is not { } capsule || Services.ColliderShapes.BoxOf(capsule) is not var (box, space))
        {
            return null;
        }

        var corners = Services.SceneEditing.Corners(box, space);
        return new Vector2(corners.Average(c => c.X), corners.Min(c => c.Y));
    }
}
