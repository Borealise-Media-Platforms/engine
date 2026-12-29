// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// A <see cref="Walker2D"/> climbs here: up or down takes hold, a jump or walking off the side lets go. It goes on an object with a collider
/// that has Is Trigger, as high as it can be climbed. At the top put a ledge, or a platform that holds from one side.
/// </summary>
[ComponentId("Borealise.Engine.Ladder2D")]
[RequireComponent(typeof(BoxCollider2D))]
public sealed class Ladder2D : Component
{
    /// <summary>Where it is in the world.</summary>
    internal Rect? Area => GetComponent<Collider2D>() is { IsActiveAndEnabled: true } collider ? PhysicsWorld2D.For(GameObject.Scene).AreaOf(collider) : null;

    public override void Awake()
    {
        if (GetComponent<Collider2D>() is { } collider)
        {
            collider.IsTrigger = true; // solid it would be a wall
        }
    }
}
