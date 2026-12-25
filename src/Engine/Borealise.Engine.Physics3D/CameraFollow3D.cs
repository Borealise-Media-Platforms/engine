// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>
/// Goes on the object with the <see cref="Camera"/>: looks at somebody from behind, or through their eyes when <see cref="Distance"/> is 0.
/// The mouse, the right stick or a finger's stick turns it, the wheel brings it nearer, and it comes closer when a wall is in between.
/// </summary>
[ComponentId("Borealise.Engine.CameraFollow3D")]
public sealed class CameraFollow3D : Component, IMovesCamera
{
    private const float FromWall = 0.2f;
    private readonly Random _dice = new();
    private Vector3 _at;
    private float _near;
    private bool _there, _locked;
    private float _shake, _shakeFor, _shakeLeft;

    [SerializeField]
    public GameObject? Target { get; set; }

    /// <summary>How far behind; 0 looks through the target's eyes.</summary>
    [SerializeField]
    public float Distance { get; set; } = 5f;

    /// <summary>The wheel changes the distance down to this; the same as <see cref="MaxDistance"/>: not at all.</summary>
    [SerializeField]
    public float MinDistance { get; set; } = 2f;

    [SerializeField]
    public float MaxDistance { get; set; } = 8f;

    /// <summary>What it looks at, from the target's origin: the eyes of somebody whose origin is between their feet.</summary>
    [SerializeField]
    public Vector3 Offset { get; set; } = new(0f, 1.6f, 0f);

    /// <summary>To the side, in the camera's own direction: over the shoulder.</summary>
    [SerializeField]
    public float Shoulder { get; set; }

    /// <summary>Degrees a pixel of mouse movement turns.</summary>
    [SerializeField]
    public float MouseSpeed { get; set; } = 0.12f;

    /// <summary>Degrees a second with the right stick.</summary>
    [SerializeField]
    public float StickSpeed { get; set; } = 170f;

    [SerializeField]
    public bool InvertY { get; set; }

    /// <summary>Hides the cursor and holds it in the window. Without this the mouse turns the view only while its right button is down.</summary>
    [SerializeField]
    public bool LockMouse { get; set; } = true;

    /// <summary>How quickly it follows; 0 sticks to the target. Through the eyes it always does.</summary>
    [SerializeField]
    public float Sharpness { get; set; } = 14f;

    /// <summary>Degrees around the target: 0 looks along -Z, 90 along -X.</summary>
    [SerializeField]
    public float Yaw { get; set; }

    /// <summary>Degrees up (above 0) or down.</summary>
    [SerializeField]
    public float Pitch { get; set; } = -15f;

    [SerializeField]
    public float MinPitch { get; set; } = -75f;

    [SerializeField]
    public float MaxPitch { get; set; } = 60f;

    /// <summary>Whether it looks through the target's eyes.</summary>
    public bool IsFirstPerson => Distance <= 0f;

    /// <summary>Where it looks along the ground, 1 long: "forward" for whoever walks.</summary>
    public Vector3 Forward => Quaternion.Euler(0f, Yaw, 0f) * Vector3.Forward;

    /// <summary>Shakes the main camera's view: 0.1 a hit, 1 an explosion.</summary>
    public static void Shake(float strength, float seconds = 0.4f) => SceneManager.ActiveScene.MainCamera?.GetComponent<CameraFollow3D>()?.ShakeView(strength, seconds);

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

    public override void OnDisable() => Hold(false);

    public override void OnDestroy() => Hold(false);

    public override void Update()
    {
        var plays = Time.TimeScale > 0f && !Input.PointerNeeded; // a pause and a conversation need the cursor
        Hold(LockMouse && plays);
        if (!plays)
        {
            return;
        }

        var turn = LockMouse || Input.GetMouseButton(MouseButton.Right) ? Input.MouseDelta * MouseSpeed : Vector2.Zero;
        var stick = Input.RightStick * (StickSpeed * Time.DeltaTime);
        var up = (stick.Y - turn.Y) * (InvertY ? -1f : 1f);
        Yaw = Mathf.Repeat(Yaw - turn.X - stick.X, 360f);
        Pitch = Math.Clamp(Pitch + up, MinPitch, MaxPitch);
        if (!IsFirstPerson && MaxDistance > MinDistance && Input.ScrollDelta.Y != 0f)
        {
            Distance = Math.Clamp(Distance * MathF.Pow(0.9f, Input.ScrollDelta.Y), MinDistance, MaxDistance);
        }
    }

    public override void LateUpdate()
    {
        if (Target is not { IsDestroyed: false } target)
        {
            return;
        }

        var turned = Quaternion.Euler(Pitch, Yaw, 0f);
        var goal = target.Transform.Position + Offset;
        _at = !_there || Sharpness <= 0f || IsFirstPerson ? goal : Vector3.Lerp(_at, goal, 1f - MathF.Exp(-Sharpness * Time.DeltaTime));
        var place = _at;
        if (!IsFirstPerson)
        {
            var right = turned * Vector3.Right;
            var middle = _at + (right * (Shoulder == 0f ? 0f : MathF.Sign(Shoulder) * Free(_at, right * MathF.Sign(Shoulder), MathF.Abs(Shoulder))));
            var free = Free(middle, turned * -Vector3.Forward, Distance);
            // Nearer at once, or a wall would be seen from inside; away again slowly.
            _near = !_there || free < _near ? free : Math.Min(free, Mathf.Lerp(_near, free, 1f - MathF.Exp(-5f * Time.DeltaTime)));
            place = middle - (turned * Vector3.Forward * _near);
        }

        _there = true;
        _shakeLeft -= Time.UnscaledDeltaTime;
        if (Shaking > 0f && Time.TimeScale > 0f)
        {
            place += turned * new Vector3(_dice.NextSingle() - 0.5f, _dice.NextSingle() - 0.5f, 0f) * Shaking;
        }

        Transform.Position = place;
        Transform.Rotation = turned;
    }

    /// <summary>How far there is room that way. What moves by itself, such as crates and people, is no wall.</summary>
    private float Free(Vector3 from, Vector3 direction, float distance) =>
        Ground.Ray(GameObject.Scene, from, direction, distance + FromWall) is { } hit ? Math.Max(0.05f, hit.Distance - FromWall) : distance;

    private void Hold(bool on)
    {
        if (on != _locked)
        {
            Input.MouseLocked = _locked = on;
        }
    }
}
