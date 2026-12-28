// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>
/// The camera of a 2D game: follows somebody smoothly, stays inside the level, shows several players at once, and shakes. Put it on the object
/// with the <see cref="Camera"/>. <see cref="CameraZone2D"/>s give parts of the level a view of their own.
/// </summary>
[ComponentId("Borealise.Engine.CameraFollow2D")]
public sealed class CameraFollow2D : Component, IMovesCamera
{
    private readonly Random _dice = new();
    private float _size, _shake, _shakeFor, _shakeLeft;
    private Vector2 _at, _ahead, _last, _heading;
    private float _stood;
    private bool _there;

    [SerializeField]
    public GameObject? Target { get; set; }

    /// <summary>More to keep in view: the camera goes to the middle of all and further away when they part.</summary>
    [SerializeField]
    public GameObject[] Others { get; set; } = [];

    /// <summary>How quickly it catches up; 0 sticks to the target.</summary>
    [SerializeField]
    public float Sharpness { get; set; } = 6f;

    /// <summary>Where the target stands in the view: (0, 1) shows more of what is above.</summary>
    [SerializeField]
    public Vector2 Offset { get; set; }

    /// <summary>The target may move this far from the middle before the camera goes along.</summary>
    [SerializeField]
    public Vector2 DeadZone { get; set; }

    /// <summary>Looks this far ahead of where the target goes.</summary>
    [SerializeField]
    public float LookAhead { get; set; }

    /// <summary>1 follows all the way; 0.1 only leans towards the target, for an arena that fits the screen.</summary>
    [SerializeField]
    public float Follow { get; set; } = 1f;

    /// <summary>The level's lower left corner. The view stays between it and <see cref="Max"/>; both the same: no limits.</summary>
    [SerializeField]
    public Vector2 Min { get; set; }

    [SerializeField]
    public Vector2 Max { get; set; }

    /// <summary>Shakes the main camera's view: 0.1 a hit, 1 an explosion. A stronger one goes on.</summary>
    public static void Shake(float strength, float seconds = 0.4f) => SceneManager.ActiveScene.MainCamera?.GetComponent<CameraFollow2D>()?.ShakeView(strength, seconds);

    /// <inheritdoc cref="Shake"/>
    public void ShakeView(float strength, float seconds = 0.4f)
    {
        if (strength * seconds > 0f && strength >= Shaking)
        {
            (_shake, _shakeFor, _shakeLeft) = (strength, seconds, seconds);
        }
    }

    private float Shaking => _shakeLeft > 0f ? _shake * _shakeLeft / _shakeFor : 0f;

    /// <summary>Goes to the target at once: after a teleport.</summary>
    public void Snap() => _there = false;

    public override void LateUpdate()
    {
        if (GetComponent<Camera>() is not { } camera)
        {
            return;
        }

        if (!_there)
        {
            (_size, _at) = (_size == 0f ? camera.OrthographicSize : _size, (Vector2)Transform.Position);
        }

        var part = !_there || Sharpness <= 0f ? 1f : 1f - MathF.Exp(-Sharpness * Time.DeltaTime);
        var (min, max, size) = (Min, Max, _size);
        if (Target is { IsDestroyed: false } target)
        {
            var at = (Vector2)target.Transform.Position;
            var (low, high) = (at, at);
            foreach (var other in Others)
            {
                if (other is { IsDestroyed: false, ActiveInHierarchy: true })
                {
                    low = Vector2.Min(low, (Vector2)other.Transform.Position);
                    high = Vector2.Max(high, (Vector2)other.Transform.Position);
                }
            }

            if (low != high)
            {
                at = (low + high) * 0.5f;
                size = MathF.Max(size, MathF.Max(((high.Y - low.Y) * 0.5f) + 1.5f, (((high.X - low.X) * 0.5f) + 1.5f) / MathF.Max(camera.Aspect, 0.01f)));
            }

            if (CameraZone2D.At(GameObject.Scene, at) is { } zone)
            {
                (min, max) = (zone.Min, zone.Max);
                size = zone.ViewSize > 0f ? zone.ViewSize : size;
            }

            var went = _there ? at - _last : Vector2.Zero;
            _last = at;
            // A body moves in physics steps, 60 a second: on a faster screen the frames between them do not mean that it stands.
            (_heading, _stood) = went.Magnitude > 0.0001f ? (went.Normalized, 0f) : (_heading, _stood + Time.DeltaTime);
            _ahead = Vector2.Lerp(_ahead, LookAhead > 0f && _there && _stood < 0.05f ? _heading * LookAhead : Vector2.Zero, _there ? 1f - MathF.Exp(-2f * Time.DeltaTime) : 1f);
            var goal = (at * Follow) + Offset + _ahead;
            var off = goal - _at;
            goal = _at + (_there ? new Vector2(Beyond(off.X, DeadZone.X), Beyond(off.Y, DeadZone.Y)) : off);
            camera.OrthographicSize += (size - camera.OrthographicSize) * part;
            var half = camera.HalfExtents;
            if (min != max)
            {
                goal = new Vector2(Inside(goal.X, half.X, min.X, max.X), Inside(goal.Y, half.Y, min.Y, max.Y));
            }

            _at = Vector2.Lerp(_at, goal, part);
            _there = true;
        }

        _shakeLeft -= Time.UnscaledDeltaTime;
        var shaken = Shaking > 0f && Time.TimeScale > 0f ? new Vector2(_dice.NextSingle() - 0.5f, _dice.NextSingle() - 0.5f) * Shaking : Vector2.Zero;
        Transform.Position = new Vector3(_at.X + shaken.X, _at.Y + shaken.Y, Transform.Position.Z);
    }

    private static float Beyond(float off, float free) => MathF.Abs(off) <= free ? 0f : off - (MathF.Sign(off) * free);

    // A level smaller than the view stands in its middle.
    private static float Inside(float at, float half, float min, float max) => max - min <= half * 2f ? (min + max) * 0.5f : Math.Clamp(at, min + half, max - half);
}

/// <summary>A part of the level with a view of its own: while the target is in it, the <see cref="CameraFollow2D"/> stays inside, and comes nearer or goes away.</summary>
[ComponentId("Borealise.Engine.CameraZone2D")]
public sealed class CameraZone2D : Component
{
    /// <summary>Around the object.</summary>
    [SerializeField]
    public Vector2 Size { get; set; } = new(16f, 9f);

    /// <summary>The camera's orthographic size in here; 0 leaves it.</summary>
    [SerializeField]
    public float ViewSize { get; set; }

    public Vector2 Min => (Vector2)Transform.Position - (Size * 0.5f);

    public Vector2 Max => (Vector2)Transform.Position + (Size * 0.5f);

    internal static CameraZone2D? At(Scene scene, Vector2 at)
    {
        foreach (var zone in scene.FindObjectsOfType<CameraZone2D>())
        {
            if (zone.IsActiveAndEnabled && at.X >= zone.Min.X && at.X <= zone.Max.X && at.Y >= zone.Min.Y && at.Y <= zone.Max.Y)
            {
                return zone;
            }
        }

        return null;
    }
}

/// <summary>A layer that moves less than the level, as if it were far away: mountains, clouds, or in front of everything.</summary>
[ComponentId("Borealise.Engine.Parallax2D")]
public sealed class Parallax2D : Component
{
    private Vector3 _start;

    /// <summary>1 goes with the camera like the sky, 0 with the level, below 0 is nearer than the level.</summary>
    [SerializeField]
    public Vector2 Distance { get; set; } = new(0.5f, 0.5f);

    /// <summary>Drifts by itself, in units a second: clouds.</summary>
    [SerializeField]
    public Vector2 Drift { get; set; }

    /// <summary>The picture repeats after so many units: it jumps back unseen, and a layer three pictures wide never ends. 0: it does not.</summary>
    [SerializeField]
    public float RepeatsAfter { get; set; }

    public override void Start() => _start = Transform.Position;

    public override void LateUpdate()
    {
        if (GameObject.Scene.MainCamera is not { } camera)
        {
            return;
        }

        var view = (Vector2)camera.Transform.Position;
        var moved = (view * Distance) + (Drift * Time.TimeSinceStart);
        if (RepeatsAfter > 0f)
        {
            moved.X += MathF.Round((view.X - _start.X - moved.X) / RepeatsAfter) * RepeatsAfter;
        }

        Transform.Position = _start + new Vector3(moved.X, moved.Y, 0f);
    }
}

/// <summary>Changes over time for sprites, beside those of <see cref="Tweens"/>.</summary>
public static class SpriteTweens
{
    public static Tween ColorTo(this SpriteRenderer sprite, Color to, float seconds, Ease ease = Ease.Out)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        var from = sprite.Color;
        return sprite.GameObject.Change("color", seconds, t => sprite.Color = Color.Lerp(from, to, Math.Clamp(t, 0f, 1f)), ease);
    }

    /// <summary>0 is gone, 1 all there.</summary>
    public static Tween FadeTo(this SpriteRenderer sprite, float alpha, float seconds, Ease ease = Ease.Out)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        return ColorTo(sprite, sprite.Color with { A = alpha }, seconds, ease);
    }

    /// <summary>A colour for a moment, and back: something was hit.</summary>
    public static Tween Flash(this SpriteRenderer sprite, Color color, float seconds = 0.15f)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        var normal = s_normal.GetValue(sprite, static s => new Normal(s.Color)).Color; // not the colour of a flash that still runs
        sprite.Color = color;
        return sprite.GameObject.Change("color", seconds, t => sprite.Color = Color.Lerp(color, normal, t), Ease.In).Then(() => s_normal.Remove(sprite));
    }

    private sealed record Normal(Color Color);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SpriteRenderer, Normal> s_normal = [];
}
