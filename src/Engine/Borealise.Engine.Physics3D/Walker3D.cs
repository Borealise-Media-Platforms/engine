// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>What stands still in a scene: floors, walls, stairs. Found by rays that pass what moves.</summary>
internal static class Ground
{
    /// <summary>The nearest thing that stands still, or null.</summary>
    public static RaycastHit? Ray(Scene scene, Vector3 from, Vector3 direction, float distance)
    {
        var world = PhysicsWorld3D.For(scene);
        for (var (passed, i) = (0f, 0); i < 6; i++)
        {
            if (world.Raycast(from + (direction * passed), direction, distance - passed) is not { } hit)
            {
                return null;
            }

            if (hit.Collider.AttachedRigidbody is null or { BodyType: RigidbodyType.Static })
            {
                return hit with { Distance = passed + hit.Distance };
            }

            passed += hit.Distance + 0.01f; // rays do not see what they start in
        }

        return null;
    }
}

/// <summary>
/// Somebody who walks, runs and jumps in 3D: W A S D or the left stick where the camera looks, Shift or a pressed stick to run, Space or A
/// to jump. Its origin is between its feet. With <see cref="UsesControls"/> off a script says where, with <see cref="Direction"/>.
/// </summary>
[ComponentId("Borealise.Engine.Walker3D")]
public sealed class Walker3D : Component, IGivesWay
{
    private bool _moved;
    private const float Late = 0.12f; // a jump pressed a little too early, or after the edge, still counts
    private float _fall, _sinceGround, _sinceJump = 1f;
    private Vector3 _pace;
    private bool _wasGrounded = true;

    /// <summary>Somebody else's computer moves it (<see cref="IGivesWay"/>).</summary>
    bool IGivesWay.GivesWay { get => _moved; set => _moved = value; }

    [SerializeField]
    public float Speed { get; set; } = 4.5f;

    [SerializeField]
    public float RunSpeed { get; set; } = 7.5f;

    /// <summary>Meters; 0 for somebody who does not jump.</summary>
    [SerializeField]
    public float JumpHeight { get; set; } = 1.3f;

    /// <summary>Meters per second, every second.</summary>
    [SerializeField]
    public float Gravity { get; set; } = 22f;

    /// <summary>How quickly it reaches its speed; in the air a third of it.</summary>
    [SerializeField]
    public float Acceleration { get; set; } = 45f;

    /// <summary>Degrees a second it turns to where it walks. Through its eyes it looks where the camera does.</summary>
    [SerializeField]
    public float TurnSpeed { get; set; } = 720f;

    /// <summary>Reads the keyboard and the gamepad. Off for somebody a script moves.</summary>
    [SerializeField]
    public bool UsesControls { get; set; } = true;

    /// <summary>Where to walk, at most 1 long: set by a script when <see cref="UsesControls"/> is off.</summary>
    public Vector3 Direction { get; set; }

    public bool Runs { get; set; }

    public bool IsGrounded => _sinceGround <= 0f;

    /// <summary>Meters per second, with the fall in Y.</summary>
    public Vector3 Velocity => new(_pace.X, _fall, _pace.Z);

    public event Action? Jumped;

    /// <summary>It is on the ground again: how fast it fell.</summary>
    public event Action<float>? Landed;

    /// <summary>Jumps as soon as it stands on something.</summary>
    public void Jump() => _sinceJump = 0f;

    /// <summary>Throws it up, from a jump pad or a hit, whether it stands or not.</summary>
    public void Throw(Vector3 velocity)
    {
        (_pace, _fall, _sinceGround) = (new Vector3(velocity.X, 0f, velocity.Z), velocity.Y, Late);
        _wasGrounded = false;
    }

    /// <summary>Puts it somewhere else, standing.</summary>
    public void Teleport(Vector3 place)
    {
        Transform.Position = place;
        (_fall, _pace) = (0f, Vector3.Zero);
        GameObject.Scene.MainCamera?.GetComponent<CameraFollow3D>()?.Snap();
    }

    public override void Awake()
    {
        if (GetComponent<CharacterController>() is null)
        {
            GameObject.AddComponent<CharacterController>();
        }
    }

    public override void Update()
    {
        if (!UsesControls)
        {
            return;
        }

        if (_moved || Input.PointerNeeded || Time.TimeScale <= 0f)
        {
            Direction = Vector3.Zero;
            return;
        }

        var keys = Vector2.ClampMagnitude(new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")), 1f);
        var forward = View is { } view ? view.Forward : Flat(GameObject.Scene.MainCamera?.Transform.Forward ?? Vector3.Forward);
        Direction = (forward * keys.Y) + (Vector3.Cross(forward, Vector3.Up) * keys.X);
        Runs = Input.GetKey(Key.ShiftLeft) || Input.GetGamepadButton(GamepadButton.LeftStick);
        if (Input.GetKeyDown(Key.Space) || Input.GetGamepadButtonDown(GamepadButton.A))
        {
            Jump();
        }
    }

    public override void FixedUpdate()
    {
        if (_moved || GetComponent<CharacterController>() is not { } body)
        {
            return;
        }

        var step = Time.DeltaTime;
        (_sinceGround, _sinceJump) = (_sinceGround + step, _sinceJump + step);
        var goal = Vector3.ClampMagnitude(new Vector3(Direction.X, 0f, Direction.Z), 1f) * (Runs ? RunSpeed : Speed);
        _pace = Vector3.MoveTowards(_pace, goal, Acceleration * (IsGrounded || _wasGrounded ? 1f : 0.33f) * step);
        _fall -= Gravity * step;
        if (_sinceJump < Late && _sinceGround < Late && JumpHeight > 0f)
        {
            _fall = MathF.Sqrt(2f * Gravity * JumpHeight);
            (_sinceGround, _sinceJump, _wasGrounded) = (Late, 1f, false);
            Jumped?.Invoke();
        }

        // Down steps and slopes it stays on the ground instead of falling from each.
        var pressed = _wasGrounded && _fall <= 0f ? MathF.Min(_fall, -MathF.Max(2f, _pace.Magnitude * 1.2f)) : _fall;
        var hits = body.Move((new Vector3(_pace.X, pressed, _pace.Z) + Carried(body)) * step);
        if (body.IsGrounded && _fall <= 0f)
        {
            if (!_wasGrounded)
            {
                Landed?.Invoke(-_fall);
            }

            (_sinceGround, _fall, _wasGrounded) = (0f, 0f, true);
        }
        else
        {
            _wasGrounded = false;
            _fall = (hits & CharacterCollision.Above) != 0 ? MathF.Min(_fall, 0f) : _fall;
        }

        Turn(step);
        foreach (var animator in Animators())
        {
            animator.SetMovement(_pace.Magnitude, _wasGrounded);
        }
    }

    private CameraFollow3D? View => GameObject.Scene.MainCamera?.GetComponent<CameraFollow3D>() is { } view && view.Target == GameObject ? view : null;

    private static Vector3 Flat(Vector3 way) => new Vector3(way.X, 0f, way.Z) is var flat && flat.Magnitude > 0.001f ? flat.Normalized : Vector3.Forward;

    private void Turn(float step)
    {
        if (View is { IsFirstPerson: true } eyes)
        {
            Transform.Rotation = Quaternion.LookRotation(eyes.Forward);
        }
        else if (Direction.Magnitude > 0.05f)
        {
            Transform.Rotation = Quaternion.RotateTowards(Transform.Rotation, Quaternion.LookRotation(Flat(Direction)), TurnSpeed * step);
        }
    }

    /// <summary>The speed of the platform it stands on.</summary>
    private Vector3 Carried(CharacterController body) =>
        _wasGrounded && PhysicsWorld3D.For(GameObject.Scene).Raycast(Transform.Position + (Vector3.Up * body.StepOffset), Vector3.Down, body.StepOffset + 0.3f) is { } hit
            && hit.Collider.AttachedRigidbody is { BodyType: RigidbodyType.Kinematic } platform ? platform.Velocity : Vector3.Zero;

    private IEnumerable<ModelAnimatorController> Animators()
    {
        if (GetComponent<ModelAnimatorController>() is { } own)
        {
            yield return own;
        }

        foreach (var part in Transform.Children)
        {
            if (part.GameObject.GetComponent<ModelAnimatorController>() is { } child)
            {
                yield return child;
            }
        }
    }
}

/// <summary>Travels to a place and back, and carries who stands on it. Needs a <see cref="Rigidbody"/> that is kinematic.</summary>
[ComponentId("Borealise.Engine.MovingPlatform3D")]
public sealed class MovingPlatform3D : Component, IGivesWay
{
    private bool _moved;
    private Vector3 _from, _to;
    private float _rest;

    /// <summary>Somebody else's computer moves it (<see cref="IGivesWay"/>).</summary>
    bool IGivesWay.GivesWay { get => _moved; set => _moved = value; }

    /// <summary>How far away the other end is.</summary>
    [SerializeField]
    public Vector3 Travel { get; set; } = new(4f, 0f, 0f);

    [SerializeField]
    public float Speed { get; set; } = 2f;

    /// <summary>How long it waits at both ends.</summary>
    [SerializeField]
    public float RestSeconds { get; set; } = 1f;

    public override void Start() => (_from, _to) = (Transform.Position, Transform.Position + Travel);

    public override void FixedUpdate()
    {
        if (_moved || (_rest -= Time.DeltaTime) > 0f)
        {
            return;
        }

        // A kinematic body goes where its object is moved to, and takes along what stands on it.
        Transform.Position = Vector3.MoveTowards(Transform.Position, _to, Speed * Time.DeltaTime);
        if (Transform.Position == _to)
        {
            (_from, _to, _rest) = (_to, _from, RestSeconds);
        }
    }
}
