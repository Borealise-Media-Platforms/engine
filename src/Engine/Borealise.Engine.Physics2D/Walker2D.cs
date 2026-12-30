// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>Where a <see cref="Walker2D"/> is looked at from.</summary>
public enum WalkerView2D
{
    /// <summary>It walks left and right, falls and jumps.</summary>
    Side,

    /// <summary>It walks every way; there is no down.</summary>
    Top,
}

/// <summary>
/// Somebody who walks in 2D, seen from the side (runs, jumps, climbs, rides platforms) or from above, by the project's actions, the keyboard or
/// a gamepad. The <see cref="CharacterController2D"/> beside it keeps it out of walls. With <see cref="UsesControls"/> off a script says where,
/// with <see cref="Direction"/>, <see cref="Runs"/> and <see cref="Jump"/>.
/// </summary>
[ComponentId("Borealise.Engine.Walker2D")]
[RequireComponent(typeof(CharacterController2D))]
public sealed class Walker2D : Component, IGivesWay
{
    private const float Never = 1000f;
    private const float WallReach = 0.06f;
    private const float WallHold = 0.15f; // after jumping off a wall it does not go straight back to it
    private bool _moved;
    private float _fall, _drift;
    private Vector2 _pace;
    private float _sinceGround = Never, _sinceJump = Never, _sinceWall = Never, _locked;
    private int _wall, _jumped;
    private bool _wasGrounded = true, _cuts;
    private Ladder2D? _ladder;

    /// <summary>Somebody else's computer moves it (<see cref="IGivesWay"/>).</summary>
    bool IGivesWay.GivesWay { get => _moved; set => _moved = value; }

    /// <summary>Seen from the side it falls and jumps, from above it walks every way.</summary>
    [SerializeField]
    public WalkerView2D View { get; set; }

    /// <summary>Units per second.</summary>
    [SerializeField]
    [Header("Walking")]
    public float WalkSpeed { get; set; } = 5f;

    /// <summary>Units per second while the run button is held.</summary>
    [SerializeField]
    public float RunSpeed { get; set; } = 8f;

    /// <summary>How quickly it reaches its speed: units per second, every second.</summary>
    [SerializeField]
    public float Acceleration { get; set; } = 60f;

    /// <summary>How quickly it stops and turns round.</summary>
    [SerializeField]
    public float Stopping { get; set; } = 80f;

    /// <summary>How much of both it has in the air: 0 keeps its way, 1 steers as on the ground.</summary>
    [SerializeField]
    [Range(0, 1)]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public float AirControl { get; set; } = 0.7f;

    /// <summary>How high it jumps, in units; the Scene view draws it. 0: it does not.</summary>
    [SerializeField]
    [Header("Jumping")]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public float JumpHeight { get; set; } = 2.5f;

    /// <summary>How high it still goes when the button is let go at once. As high as Jump Height: every jump is the same.</summary>
    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public float ShortJump { get; set; } = 0.8f;

    /// <summary>Jumps before it has to stand again: 2 for a double jump.</summary>
    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public int Jumps { get; set; } = 1;

    /// <summary>For how many seconds it can still jump after running off an edge.</summary>
    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public float CoyoteTime { get; set; } = 0.1f;

    /// <summary>A jump pressed this many seconds before landing still counts.</summary>
    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public float JumpBuffer { get; set; } = 0.12f;

    /// <summary>What pulls it down on its way up. It has its own: the scene's gravity does not reach it.</summary>
    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public float Gravity { get; set; } = 35f;

    /// <summary>What pulls it down on its way down. More than Gravity makes a jump feel less like floating.</summary>
    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public float FallGravity { get; set; } = 50f;

    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public float MaxFallSpeed { get; set; } = 20f;

    /// <summary>It slides down walls it is pressed against, and jumps off them.</summary>
    [SerializeField]
    [Header("Walls and ladders")]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public bool WallJumps { get; set; }

    /// <summary>How fast it slides down a wall.</summary>
    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    [ShowWhen(nameof(WallJumps), true)]
    public float WallSlideSpeed { get; set; } = 2.5f;

    /// <summary>How fast it goes away from a wall it jumps off. It goes as high as from the ground.</summary>
    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    [ShowWhen(nameof(WallJumps), true)]
    public float WallJumpSpeed { get; set; } = 7f;

    /// <summary>On a <see cref="Ladder2D"/>, units per second.</summary>
    [SerializeField]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public float ClimbSpeed { get; set; } = 3.5f;

    /// <summary>Turns its picture, or the pictures right under it, to where it walks. They have to look right.</summary>
    [SerializeField]
    [Header("Controls")]
    public bool TurnsPicture { get; set; } = true;

    /// <summary>Listens to the player. Off for somebody a script moves.</summary>
    [SerializeField]
    public bool UsesControls { get; set; } = true;

    /// <summary>The action to walk with. Without one of that name in the project: W A S D, the arrows and the left stick.</summary>
    [SerializeField]
    [ShowWhen(nameof(UsesControls), true)]
    public string MoveAction { get; set; } = "move";

    /// <summary>The action to jump with. Without one of that name in the project: Space and A on a gamepad.</summary>
    [SerializeField]
    [ShowWhen(nameof(UsesControls), true)]
    [ShowWhen(nameof(View), WalkerView2D.Side)]
    public string JumpAction { get; set; } = "jump";

    /// <summary>The action to run with. Without one of that name in the project: Shift and X on a gamepad.</summary>
    [SerializeField]
    [ShowWhen(nameof(UsesControls), true)]
    public string RunAction { get; set; } = "run";

    /// <summary>Where to walk, at most 1 long: set by a script when <see cref="UsesControls"/> is off. Up and down are for ladders and, held down in a jump, to get down from a platform.</summary>
    public Vector2 Direction { get; set; }

    public bool Runs { get; set; }

    /// <summary>The jump button is still held; let go early makes a <see cref="ShortJump"/>.</summary>
    public bool HoldsJump { get; set; } = true;

    public bool IsGrounded => _wasGrounded && View == WalkerView2D.Side;

    public bool IsClimbing => _ladder is not null;

    /// <summary>It slides down a wall.</summary>
    public bool IsOnWall { get; private set; }

    /// <summary>Units per second, without what the ground it stands on does.</summary>
    public Vector2 Velocity => View == WalkerView2D.Top ? _pace : new Vector2(_pace.X + _drift, _fall);

    public event Action? Jumped;

    /// <summary>It is on the ground again: how fast it fell.</summary>
    public event Action<float>? Landed;

    /// <summary>It is in the air, by a jump or over an edge.</summary>
    public event Action? LeftGround;

    /// <summary>Jumps as soon as it can, within <see cref="JumpBuffer"/>.</summary>
    public void Jump() => _sinceJump = 0f;

    /// <summary>Throws it, from a spring or a hit, whether it stands or not.</summary>
    public void Throw(Vector2 velocity)
    {
        LetGo();
        _pace = View == WalkerView2D.Top ? velocity : new Vector2(velocity.X, 0f);
        (_fall, _drift, _sinceGround, _cuts) = (velocity.Y, 0f, Never, false);
        Leave();
    }

    /// <summary>Puts it somewhere else, standing.</summary>
    public void Teleport(Vector2 place)
    {
        LetGo();
        (_fall, _drift, _pace) = (0f, 0f, Vector2.Zero);
        if (GetComponent<Rigidbody2D>() is { } body)
        {
            body.Teleport(place);
        }
        else
        {
            Transform.Position = new Vector3(place, Transform.Position.Z);
        }
    }

    /// <summary>The way of a jump from where it stands: the points its feet go through, from the first one at 0, 0, until they are as high again.</summary>
    /// <param name="speed">Sideways, in units per second.</param>
    public IReadOnlyList<Vector2> JumpArc(float speed, int points = 24)
    {
        if (JumpHeight <= 0f || Gravity <= 0f || FallGravity <= 0f || points < 2)
        {
            return [];
        }

        var up = MathF.Sqrt(2f * JumpHeight / Gravity);
        var fastest = MathF.Max(MaxFallSpeed, 0.01f);
        var untilFastest = fastest / FallGravity;
        var fallen = FallGravity * untilFastest * untilFastest * 0.5f;
        var down = fallen >= JumpHeight ? MathF.Sqrt(2f * JumpHeight / FallGravity) : untilFastest + ((JumpHeight - fallen) / fastest);
        return [.. Enumerable.Range(0, points).Select(i => (up + down) * i / (points - 1)).Select(t =>
        {
            var falls = t - up;
            var below = falls <= 0f ? Gravity * falls * falls * 0.5f
                : falls <= untilFastest ? FallGravity * falls * falls * 0.5f
                : fallen + ((falls - untilFastest) * fastest);
            return new Vector2(speed * t, JumpHeight - below);
        })];
    }

    public override void Awake()
    {
        if (GetComponent<CharacterController2D>() is null)
        {
            GameObject.AddComponent<CharacterController2D>();
        }
    }

    public override void OnDisable() => LetGo();

    public override void Update()
    {
        if (!UsesControls)
        {
            return;
        }

        if (_moved || Time.TimeScale <= 0f)
        {
            (Direction, _sinceJump) = (Vector2.Zero, Never); // what is pressed in a pause does not happen after it
            return;
        }

        var actions = Input.Actions;
        Direction = actions?.Find(MoveAction) is { } move ? move.Vector : Vector2.ClampMagnitude(new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")), 1f);
        Runs = actions?.Find(RunAction) is { } run ? run.IsHeld : Input.GetKey(Key.ShiftLeft) || Input.GetKey(Key.ShiftRight) || Input.GetGamepadButton(GamepadButton.X);
        var jump = actions?.Find(JumpAction);
        HoldsJump = jump?.IsHeld ?? (Input.GetKey(Key.Space) || Input.GetGamepadButton(GamepadButton.A));
        if (jump?.WasPressed ?? (Input.GetKeyDown(Key.Space) || Input.GetGamepadButtonDown(GamepadButton.A)))
        {
            Jump();
        }
    }

    public override void FixedUpdate()
    {
        if (_moved || GetComponent<CharacterController2D>() is not { IsActiveAndEnabled: true } body)
        {
            return;
        }

        var step = Time.DeltaTime;
        if (View == WalkerView2D.Top)
        {
            WalkEveryWay(body, step);
        }
        else if (_ladder is null || !Climb(body, _ladder, step))
        {
            WalkAndFall(body, step);
        }

        Face();
        foreach (var animator in Of<AnimatorStates>())
        {
            animator.SetMovement(View == WalkerView2D.Top ? _pace.Magnitude : MathF.Abs(_pace.X), _wasGrounded || View == WalkerView2D.Top);
        }
    }

    private void WalkEveryWay(CharacterController2D body, float step)
    {
        LetGo();
        var goal = Vector2.ClampMagnitude(Direction, 1f) * (Runs ? RunSpeed : WalkSpeed);
        _pace = Vector2.MoveTowards(_pace, goal, (Speeds(_pace, goal) ? Acceleration : Stopping) * step);
        var hits = body.Slide(_pace * step);
        if (!body.IsPushing)
        {
            _pace = new Vector2(Stopped(_pace.X, hits, CharacterCollision2D.Left, CharacterCollision2D.Right), Stopped(_pace.Y, hits, CharacterCollision2D.Below, CharacterCollision2D.Above));
        }
    }

    private void WalkAndFall(CharacterController2D body, float step)
    {
        (_sinceGround, _sinceJump, _sinceWall, _locked) = (_sinceGround + step, _sinceJump + step, _sinceWall + step, _locked - step);
        if (MathF.Abs(Direction.Y) > 0.5f && Take(body))
        {
            return;
        }

        var goal = new Vector2(Math.Clamp(Direction.X, -1f, 1f) * (Runs ? RunSpeed : WalkSpeed), 0f);
        if (_locked <= 0f)
        {
            _pace = Vector2.MoveTowards(_pace, goal, (Speeds(_pace, goal) ? Acceleration : Stopping) * (_wasGrounded ? 1f : AirControl) * step);
        }

        FindWall(body);
        if (_sinceJump <= JumpBuffer + 1e-4f && JumpHeight > 0f)
        {
            TryJump(body);
        }

        if (_cuts && !HoldsJump && _fall > 0f)
        {
            // As fast as it would be there in a jump that is only that high.
            _fall = MathF.Min(_fall, MathF.Sqrt(2f * Gravity * Math.Clamp(ShortJump, 0f, JumpHeight)));
            _cuts = false;
        }

        var before = _fall;
        var up = Falls(step);
        if (IsOnWall && _fall < -WallSlideSpeed)
        {
            (_fall, up) = (-WallSlideSpeed, -WallSlideSpeed * step);
        }

        var ground = body.GroundVelocity;
        var hits = body.Move(new Vector2((_pace.X + _drift) * step, up));
        if (body.IsGrounded)
        {
            if (!_wasGrounded)
            {
                Landed?.Invoke(MathF.Max(0f, -MathF.Min(before, _fall)));
            }

            (_wasGrounded, _sinceGround, _jumped, _fall, _drift, _cuts) = (true, 0f, 0, 0f, 0f, false);
        }
        else
        {
            if (_wasGrounded)
            {
                (_drift, _fall) = (ground.X, _fall + ground.Y); // over an edge: it goes on as fast as what it stood on
            }

            Leave();
            if ((hits & CharacterCollision2D.Above) != 0)
            {
                _fall = MathF.Min(_fall, 0f);
            }
        }

        if (!body.IsPushing && (hits & CharacterCollision2D.Sides) != 0)
        {
            (_pace.X, _drift) = (Stopped(_pace.X, hits, CharacterCollision2D.Left, CharacterCollision2D.Right), 0f);
        }
    }

    /// <summary>How far it goes up or down in a step, exactly: a jump is as high at 30 steps a second as at 120.</summary>
    private float Falls(float step)
    {
        if (_wasGrounded && _fall <= 0f)
        {
            _fall = -FallGravity * step;
            return _fall * step * 0.5f;
        }

        var up = 0f;
        if (_fall > 0f)
        {
            var rising = Gravity > 0f ? MathF.Min(step, _fall / Gravity) : step;
            up = (_fall * rising) - (Gravity * rising * rising * 0.5f);
            _fall -= Gravity * rising;
            step -= rising;
            if (step <= 1e-6f)
            {
                return up;
            }

            _fall = 0f;
        }

        var after = MathF.Max(_fall - (FallGravity * step), -MaxFallSpeed);
        up += (_fall + after) * 0.5f * step;
        _fall = after;
        return up;
    }

    private void TryJump(CharacterController2D body)
    {
        var stands = _wasGrounded || _sinceGround <= CoyoteTime + 1e-4f;
        if (_wasGrounded && Direction.Y < -0.5f && body.Ground is { OneWay: true })
        {
            body.DropThrough();
            _sinceJump = Never;
            return;
        }

        if (stands)
        {
            _jumped = 1;
            Leap(body.GroundVelocity);
        }
        else if (WallJumps && _sinceWall <= CoyoteTime + 1e-4f)
        {
            _jumped = Math.Max(_jumped, 1);
            _pace.X = -_wall * WallJumpSpeed;
            (_locked, _sinceWall, IsOnWall) = (WallHold, Never, false);
            Leap(Vector2.Zero);
        }
        else if (Math.Max(_jumped, 1) < Jumps)
        {
            _jumped = Math.Max(_jumped, 1) + 1; // the one from the ground is gone with the ground
            Leap(new Vector2(_drift, 0f));
        }
    }

    private void Leap(Vector2 carried)
    {
        (_fall, _drift) = (MathF.Sqrt(2f * Gravity * JumpHeight) + carried.Y, carried.X);
        (_sinceGround, _sinceJump, _cuts) = (Never, Never, true);
        Leave();
        Jumped?.Invoke();
    }

    private void Leave()
    {
        if (_wasGrounded)
        {
            _wasGrounded = false;
            LeftGround?.Invoke();
        }
    }

    private void FindWall(CharacterController2D body)
    {
        IsOnWall = false;
        if (!WallJumps || _wasGrounded || body.Capsule is not { } capsule)
        {
            return;
        }

        var world = PhysicsWorld2D.For(GameObject.Scene);
        var toward = MathF.Sign(Direction.X);
        foreach (var side in (ReadOnlySpan<int>)[toward == 0 ? 1 : toward, toward == 0 ? -1 : -toward])
        {
            if (world.Sweep(body, capsule, (Vector2)Transform.Position, new Vector2(side * WallReach, 0f)) is { } met && MathF.Abs(met.Normal.Y) < 0.2f)
            {
                (_wall, _sinceWall) = (side, 0f);
                IsOnWall = side == toward && _fall < 0f;
                return;
            }
        }
    }

    /// <summary>Takes hold of a ladder, when it wants up or down and there is one.</summary>
    private bool Take(CharacterController2D body)
    {
        if (body.Capsule is not { } capsule || _fall > 0f)
        {
            return false; // it jumps past
        }

        var (at, feet) = ((Vector2)Transform.Position, body.Feet);
        foreach (var ladder in GameObject.Scene.World.Pool<Ladder2D>().Components)
        {
            if (ladder is not { IsActiveAndEnabled: true } || ladder.Area is not { } area || at.X < area.Min.X || at.X > area.Max.X)
            {
                continue;
            }

            var middle = (feet + capsule.Around(at).B.Y) * 0.5f;
            if (Direction.Y > 0f ? feet < area.Max.Y - 0.1f && middle > area.Min.Y : feet > area.Min.Y + 0.1f && feet < area.Max.Y + 0.1f)
            {
                (_ladder, body.Climbs, _fall, _drift, _jumped, IsOnWall) = (ladder, true, 0f, 0f, 0, false);
                Leave();
                return Climb(body, ladder, Time.DeltaTime);
            }
        }

        return false;
    }

    /// <summary>False: it is off the ladder.</summary>
    private bool Climb(CharacterController2D body, Ladder2D ladder, float step)
    {
        if (ladder is not { IsDestroyed: false, IsActiveAndEnabled: true } || ladder.Area is not { } area || Transform.Position.X < area.Min.X || Transform.Position.X > area.Max.X)
        {
            LetGo();
            return false;
        }

        _sinceJump += step;
        if (_sinceJump <= JumpBuffer + 1e-4f)
        {
            LetGo();
            if (Direction.Y < -0.5f || JumpHeight <= 0f)
            {
                _sinceJump = Never; // only lets go
            }
            else
            {
                _jumped = 1;
                Leap(Vector2.Zero);
            }

            return false;
        }

        var feet = body.Feet;
        _pace = new Vector2(Direction.X, Direction.Y) * ClimbSpeed;
        var up = MathF.Min(_pace.Y * step, MathF.Max(0f, area.Max.Y + 0.02f - feet));
        var hits = body.Slide(new Vector2(_pace.X * step, up));
        _fall = 0f;
        _pace.Y = 0f;
        if ((up < 0f && (hits & CharacterCollision2D.Below) != 0) || body.Feet < area.Min.Y)
        {
            LetGo();
        }
        else if (feet >= area.Max.Y)
        {
            // On top: it stands when there is a platform or a ledge, and else holds on.
            body.Climbs = false;
            _ = body.Move(new Vector2(0f, -0.03f));
            if (body.IsGrounded)
            {
                LetGo();
                (_wasGrounded, _sinceGround) = (true, 0f);
            }
            else
            {
                _ = body.Slide(new Vector2(0f, 0.03f));
                body.Climbs = true;
            }
        }

        return true;
    }

    private void LetGo()
    {
        if (_ladder is null)
        {
            return;
        }

        _ladder = null;
        if (GetComponent<CharacterController2D>() is { } body)
        {
            body.Climbs = false;
        }
    }

    private static bool Speeds(Vector2 now, Vector2 goal) => goal.Magnitude >= now.Magnitude && Vector2.Dot(now, goal) >= 0f;

    private static float Stopped(float pace, CharacterCollision2D hits, CharacterCollision2D less, CharacterCollision2D more) =>
        (pace < 0f && (hits & less) != 0) || (pace > 0f && (hits & more) != 0) ? 0f : pace;

    private void Face()
    {
        if (!TurnsPicture || MathF.Abs(Direction.X) < 0.1f)
        {
            return;
        }

        foreach (var picture in Of<SpriteRenderer>())
        {
            picture.FlipX = Direction.X < 0f;
        }
    }

    /// <summary>Its own, and those of the objects right under it.</summary>
    private IEnumerable<T> Of<T>()
        where T : Component
    {
        if (GetComponent<T>() is { } own)
        {
            yield return own;
        }

        foreach (var part in Transform.Children)
        {
            if (part.GameObject.GetComponent<T>() is { } child)
            {
                yield return child;
            }
        }
    }
}
