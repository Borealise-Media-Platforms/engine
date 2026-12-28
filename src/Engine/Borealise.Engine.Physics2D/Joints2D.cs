// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>
/// Ties this object's <see cref="Rigidbody2D"/> to <see cref="ConnectedBody"/>, or to where it is in the world when none is given. The anchors are in
/// the bodies' own space.
/// </summary>
public abstract class Joint2D : Component
{
    private Rigidbody2D? _connected;
    private Vector2 _anchor, _connectedAnchor;
    private bool _collide;

    [SerializeField]
    public Rigidbody2D? ConnectedBody { get => _connected; set => Set(ref _connected, value, moves: true); }

    [SerializeField]
    public Vector2 Anchor { get => _anchor; set => Set(ref _anchor, value, moves: true); }

    /// <summary>On the other body; without one, a place in the world, and (0, 0) then means where the anchor is at the start.</summary>
    [SerializeField]
    public Vector2 ConnectedAnchor { get => _connectedAnchor; set => Set(ref _connectedAnchor, value, moves: true); }

    /// <summary>Whether the two bodies still bump into each other.</summary>
    [SerializeField]
    public bool EnableCollision { get => _collide; set => Set(ref _collide, value); }

    internal bool Dirty { get; set; } = true;

    /// <summary>
    /// How things were placed when the joint was first made: the angle 0 of a hinge, the length of a rope without one, the place in the world. A
    /// changed motor or a body that is built again must not take where they are now for that.
    /// </summary>
    internal (float Angle, float Apart, Vector2 End)? Rest { get; set; }

    public override void OnEnable() => PhysicsWorld2D.Joined(this);

    public override void OnDisable()
    {
        Rest = null;
        PhysicsWorld2D.Joined(this);
    }

    protected override void OnMovedToScene(Scene previous) => PhysicsWorld2D.Moved(this, previous);

    private protected void Set<T>(ref T field, T value, bool moves = false)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            Dirty = true;
            Rest = moves ? null : Rest;
        }
    }
}

/// <summary>The anchors stay together and the bodies turn around them: doors, wheels, seesaws, chains, a bridge of planks.</summary>
[ComponentId("Borealise.Engine.HingeJoint2D")]
public sealed class HingeJoint2D : Joint2D
{
    private bool _limits;
    private float _lower = -45f, _upper = 45f, _speed, _torque;

    /// <summary>Turns only between <see cref="LowerAngle"/> and <see cref="UpperAngle"/>.</summary>
    [SerializeField]
    public bool UseLimits { get => _limits; set => Set(ref _limits, value); }

    /// <summary>Degrees.</summary>
    [SerializeField]
    public float LowerAngle { get => _lower; set => Set(ref _lower, Math.Clamp(value, -178f, 178f)); }

    [SerializeField]
    public float UpperAngle { get => _upper; set => Set(ref _upper, Math.Clamp(value, -178f, 178f)); }

    /// <summary>A motor turns it by so many degrees a second, as strongly as <see cref="MotorTorque"/>.</summary>
    [SerializeField]
    public float MotorSpeed { get => _speed; set => Set(ref _speed, value); }

    /// <summary>0: no motor.</summary>
    [SerializeField]
    public float MotorTorque { get => _torque; set => Set(ref _torque, Math.Max(0f, value)); }
}

/// <summary>The anchors stay at most so far apart: a rope, a leash, a grappling hook.</summary>
[ComponentId("Borealise.Engine.RopeJoint2D")]
public sealed class RopeJoint2D : Joint2D
{
    private float _length;

    /// <summary>0: as far as they are apart at the start.</summary>
    [SerializeField]
    public float Length { get => _length; set => Set(ref _length, Math.Max(0f, value)); }
}

/// <summary>Pulls the anchors to a distance like a spring: suspension, a bungee, a jelly.</summary>
[ComponentId("Borealise.Engine.SpringJoint2D")]
public sealed class SpringJoint2D : Joint2D
{
    private float _distance, _frequency = 2f, _damping = 0.3f;

    /// <summary>0: as far as they are apart at the start.</summary>
    [SerializeField]
    public float Distance { get => _distance; set => Set(ref _distance, Math.Max(0f, value)); }

    /// <summary>Swings a second: more is stiffer.</summary>
    [SerializeField]
    public float Frequency { get => _frequency; set => Set(ref _frequency, Math.Clamp(value, 0.01f, 30f)); }

    /// <summary>0 swings for long, 1 settles at once.</summary>
    [SerializeField]
    public float DampingRatio { get => _damping; set => Set(ref _damping, Math.Max(0f, value)); }
}
