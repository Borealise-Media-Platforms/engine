// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

public enum LightGrip
{
    Radius,
    Core,

    /// <summary>One of the two sides of a spot's cone.</summary>
    Cone,

    /// <summary>A corner of a shadow caster's own shape.</summary>
    Corner,

    /// <summary>Between two corners: taking it makes a new one.</summary>
    Edge,
}

/// <summary>Something to take hold of on a 2D light or a shadow caster.</summary>
/// <param name="Index">Which side, corner or edge.</param>
public readonly record struct LightHandle(Component Owner, LightGrip Grip, int Index, Vector2 At);

/// <summary>What 2D lights and the own shapes of shadow casters look like in the Scene view, and what dragging their handles does.</summary>
public static class LightShapes
{
    private const float ConeAt = 0.7f; // of the radius: apart from the one at its end

    /// <summary>The handles of an object, those to be hit first in front.</summary>
    public static IEnumerable<LightHandle> Of(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        foreach (var light in gameObject.GetComponents<Light2D>())
        {
            var (at, radius, way) = ((Vector2)light.Transform.Position, light.WorldRadius, light.Direction);
            if (light.Kind == LightKind2D.Spot)
            {
                yield return new LightHandle(light, LightGrip.Cone, 1, at + (Vector2.Rotate(way, light.Angle * 0.5f) * radius * ConeAt));
                yield return new LightHandle(light, LightGrip.Cone, -1, at + (Vector2.Rotate(way, light.Angle * -0.5f) * radius * ConeAt));
                yield return new LightHandle(light, LightGrip.Radius, 0, at + (way * radius));
            }
            else
            {
                // To the left and down, where the arrows of the move tool are not.
                yield return new LightHandle(light, LightGrip.Radius, 0, at + (Vector2.Left * radius));
                yield return new LightHandle(light, LightGrip.Radius, 1, at + (Vector2.Down * radius));
            }

            if (light.Core > 0f)
            {
                yield return new LightHandle(light, LightGrip.Core, 0, at + ((light.Kind == LightKind2D.Spot ? way : Vector2.Left) * radius * light.Core));
            }
        }

        foreach (var caster in gameObject.GetComponents<ShadowCaster2D>().Where(c => c.Shape == ShadowShape2D.Own))
        {
            var corners = Corners(caster);
            for (var i = 0; i < corners.Length; i++)
            {
                yield return new LightHandle(caster, LightGrip.Corner, i, corners[i]);
            }

            for (var i = 0; i < corners.Length; i++)
            {
                yield return new LightHandle(caster, LightGrip.Edge, i, (corners[i] + corners[(i + 1) % corners.Length]) * 0.5f);
            }
        }
    }

    /// <summary>The corners of a caster's own shape in the world.</summary>
    public static Vector2[] Corners(ShadowCaster2D caster)
    {
        ArgumentNullException.ThrowIfNull(caster);
        var world = caster.Transform.LocalToWorldMatrix;
        return [.. caster.Points.Select(p => (Vector2)world.MultiplyPoint3x4(p))];
    }

    /// <summary>Drags a handle to a place in the world. An edge becomes a corner: go on with the handle this gives back.</summary>
    public static LightHandle Drag(LightHandle handle, Vector2 world)
    {
        switch (handle.Owner)
        {
            case Light2D light:
                var from = world - (Vector2)light.Transform.Position;
                var scale = light.WorldRadius / light.Radius;
                if (handle.Grip == LightGrip.Radius && scale > 0f)
                {
                    light.Radius = from.Magnitude / scale;
                }
                else if (handle.Grip == LightGrip.Core && light.WorldRadius > 0f)
                {
                    light.Core = MathF.Max(0.01f, from.Magnitude / light.WorldRadius); // at 0 the handle would be gone from the hand
                }
                else if (handle.Grip == LightGrip.Cone && from.SqrMagnitude > 0f)
                {
                    var way = light.Direction;
                    light.Angle = MathF.Abs(MathF.Atan2((way.X * from.Y) - (way.Y * from.X), Vector2.Dot(way, from))) * 2f * Mathf.Rad2Deg;
                }

                break;
            case ShadowCaster2D caster when handle.Index < caster.Points.Length:
                var local = (Vector2)caster.Transform.LocalToWorldMatrix.Inverse.MultiplyPoint3x4(world);
                if (handle.Grip == LightGrip.Edge)
                {
                    caster.Points = [.. caster.Points[..(handle.Index + 1)], local, .. caster.Points[(handle.Index + 1)..]];
                    return new LightHandle(caster, LightGrip.Corner, handle.Index + 1, world);
                }

                caster.Points = [.. caster.Points.Select((p, i) => i == handle.Index ? local : p)];
                break;
        }

        return handle with { At = world };
    }

    /// <summary>Takes a corner away; a shape keeps three.</summary>
    public static bool Remove(LightHandle handle)
    {
        if (handle is not { Grip: LightGrip.Corner, Owner: ShadowCaster2D { Points.Length: > 3 } caster } || handle.Index >= caster.Points.Length)
        {
            return false;
        }

        caster.Points = [.. caster.Points.Where((_, i) => i != handle.Index)];
        return true;
    }
}
