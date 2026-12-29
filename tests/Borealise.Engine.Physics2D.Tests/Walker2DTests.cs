// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Xunit;

namespace Borealise.Engine.Physics2D.Tests;

/// <summary>Somebody who walks and jumps, run as in a game. The capsule is 0.8 wide and 1.8 high: standing on 0 its middle is at about 0.9.</summary>
public sealed class Walker2DTests
{
    private readonly Scene _scene = new() { RethrowScriptExceptions = true };
    private float _step = 1f / 60f;
    private long _frame;

    private void Run(float seconds, Action? each = null)
    {
        for (var i = 0; i < MathF.Round(seconds / _step); i++)
        {
            _frame++;
            _scene.FixedUpdate(_step);
            _scene.Update(new FrameTime(_step, _step, _frame * _step, _frame * _step, _frame));
            each?.Invoke();
        }
    }

    private GameObject Box(float x, float y, float width, float height, float angle = 0f)
    {
        var made = _scene.CreateGameObject("Box");
        made.Transform.Position = new Vector3(x, y, 0f);
        made.Transform.Rotation2D = angle;
        made.AddComponent<BoxCollider2D>().Size = new Vector2(width, height);
        return made;
    }

    private Walker2D Hero(float x = 0f, float y = 0.95f, WalkerView2D view = WalkerView2D.Side)
    {
        var hero = _scene.CreateGameObject("Hero");
        hero.Transform.Position = new Vector3(x, y, 0f);
        var walker = hero.AddComponent<Walker2D>();
        (walker.UsesControls, walker.View) = (false, view);
        return walker;
    }

    private static float X(Component of) => of.Transform.Position.X;

    private static float Y(Component of) => of.Transform.Position.Y;

    private static CharacterController2D Body(Walker2D walker) => walker.GetComponent<CharacterController2D>()!;

    [Fact]
    public void AFloorOfManyBoxes_NeverSlowsItDown()
    {
        for (var i = 0; i < 20; i++)
        {
            Box(i, -0.5f, 1f, 1f);
        }

        var hero = Hero();
        _scene.Start();
        Run(0.2f);
        Assert.True(hero.IsGrounded);
        hero.Direction = Vector2.UnitX;
        Run(0.3f);
        var (before, y) = (X(hero), Y(hero));
        Run(2.5f, () =>
        {
            Assert.Equal(hero.WalkSpeed * _step, X(hero) - before, 3);
            Assert.Equal(y, Y(hero), 3);
            before = X(hero);
        });
    }

    [Fact]
    public void AFloorOfTiles_IsAsSmooth_AndAWallOfThemStops()
    {
        var map = _scene.CreateGameObject("Map").AddComponent<Tilemap>();
        for (var x = -3; x < 12; x++)
        {
            map.SetTile(x, -1, 0);
        }

        for (var y = 0; y < 5; y++)
        {
            map.SetTile(8, y, 0);
        }

        map.GameObject.AddComponent<TilemapCollider2D>();
        var hero = Hero();
        _scene.Start();
        Run(0.2f);
        hero.Direction = Vector2.UnitX;
        Run(0.2f);
        var y0 = Y(hero);
        Run(2f, () => Assert.Equal(y0, Y(hero), 3));
        Assert.InRange(X(hero), 7.5f, 7.6f);
        hero.Jump();
        Run(0.3f); // up along the tiles without catching
        Assert.True(Y(hero) > 2f);
    }

    [Theory]
    [InlineData(48f, true)]
    [InlineData(53f, false)]
    public void ASlope_IsWalkedUpToTheLimit(float angle, bool climbs)
    {
        Box(-5f, -0.5f, 12f, 1f);
        var (sin, cos) = MathF.SinCos(angle * Mathf.Deg2Rad);
        Box(1f + (5f * cos) + (0.5f * sin), (5f * sin) - (0.5f * cos), 10f, 1f, angle);
        var hero = Hero(-1f);
        _scene.Start();
        hero.Direction = Vector2.UnitX;
        Run(1.4f);
        if (!climbs)
        {
            Assert.InRange(Y(hero), 0.85f, 1.25f);
            return;
        }

        Assert.True(Y(hero) > 2.5f, $"got to {Y(hero)}");
        hero.Direction = Vector2.Zero;
        Run(0.3f);
        var stands = hero.Transform.Position;
        Run(1f);
        Assert.Equal(stands.X, X(hero), 3); // does not slide down
        hero.Direction = -Vector2.UnitX;
        Run(0.4f, () => Assert.True(hero.IsGrounded)); // nor hop down
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void AJump_GoesAsHighAsItSays(int rate)
    {
        _step = 1f / rate;
        Box(0f, -0.5f, 10f, 1f);
        var hero = Hero();
        var (jumped, landed, left) = (0, 0f, 0);
        hero.Jumped += () => jumped++;
        hero.Landed += speed => landed = speed;
        hero.LeftGround += () => left++;
        _scene.Start();
        Run(0.2f);
        var (floor, top) = (Y(hero), 0f);
        hero.Jump();
        Run(1.2f, () => top = MathF.Max(top, Y(hero) - floor));
        Assert.InRange(top, hero.JumpHeight - 0.05f, hero.JumpHeight + 0.001f);
        Assert.Equal((1, 1), (jumped, left));
        Assert.InRange(landed, 12f, 17f);
        Assert.Equal(floor, Y(hero), 2);
    }

    [Fact]
    public void AJumpLetGo_IsAShortOne_AndTheArcIsTheWayItGoes()
    {
        Box(0f, -0.5f, 60f, 1f);
        var hero = Hero();
        _scene.Start();
        Run(0.2f);
        var (floor, top) = (Y(hero), 0f);
        hero.HoldsJump = false;
        hero.Jump();
        Run(1f, () => top = MathF.Max(top, Y(hero) - floor));
        Assert.InRange(top, hero.ShortJump - 0.05f, hero.ShortJump + 0.1f);

        hero.HoldsJump = true;
        hero.Direction = Vector2.UnitX;
        Run(0.5f);
        var from = X(hero);
        hero.Jump();
        Run(_step);
        while (!hero.IsGrounded)
        {
            Run(_step);
        }

        var arc = hero.JumpArc(hero.WalkSpeed);
        Assert.InRange(X(hero) - from, arc[^1].X - 0.15f, arc[^1].X + 0.15f);
        Assert.Equal(hero.JumpHeight, arc.Max(p => p.Y), 1);
        Assert.Equal((0f, 0f), (MathF.Round(arc[0].Y, 3), MathF.Round(arc[^1].Y, 3)));
    }

    [Theory]
    [InlineData(0.06f, true)]
    [InlineData(0.2f, false)]
    public void AfterAnEdge_ItCanStillJump_ForAMoment(float late, bool jumps)
    {
        Box(-5f, -0.5f, 10f, 1f);
        var hero = Hero(-1f);
        var jumped = false;
        hero.Jumped += () => jumped = true;
        _scene.Start();
        Run(0.1f);
        hero.Direction = Vector2.UnitX;
        while (hero.IsGrounded)
        {
            Run(_step);
        }

        Run(late);
        hero.Jump();
        Run(0.05f);
        Assert.Equal(jumps, jumped);
    }

    [Fact]
    public void AJumpPressedTooEarly_Counts_AndADoubleJumpIsOneMore()
    {
        Box(0f, -0.5f, 10f, 1f);
        var hero = Hero(0f, 1.2f);
        hero.Jumps = 2;
        var jumped = 0;
        hero.Jumped += () => jumped++;
        _scene.Start();
        Run(0.02f);
        hero.Jumps = 1;
        hero.Jump();
        Run(0.3f);
        Assert.Equal(1, jumped);
        hero.Jump();
        Run(0.05f);
        Assert.Equal(1, jumped);
        hero.Jumps = 2;
        hero.Jump();
        Run(0.05f);
        hero.Jump();
        Run(0.05f);
        Assert.Equal(2, jumped);
    }

    [Theory]
    [InlineData(2f, 0f)]
    [InlineData(0f, 2f)]
    [InlineData(0f, -6f)]
    [InlineData(1.5f, -1.5f)]
    public void APlatform_CarriesIt(float x, float y)
    {
        var platform = Box(0f, -0.5f, 4f, 1f);
        var moves = platform.AddComponent<Rigidbody2D>();
        moves.BodyType = RigidbodyType2D.Kinematic;
        var hero = Hero();
        _scene.Start();
        Run(0.2f);
        moves.Velocity = new Vector2(x, y);
        Run(0.1f);
        var off = hero.Transform.Position - platform.Transform.Position;
        Run(1f, () => Assert.True(hero.IsGrounded));
        var now = hero.Transform.Position - platform.Transform.Position;
        Assert.Equal(off.X, now.X, 2);
        Assert.Equal(off.Y, now.Y, 2);

        hero.Jump(); // it keeps the platform's speed: it comes down where it stood
        Run(_step);
        Assert.False(hero.IsGrounded);
        while (!hero.IsGrounded && Y(hero) > -30f)
        {
            Run(_step);
        }

        Assert.InRange(X(hero) - platform.Transform.Position.X, off.X - 0.15f, off.X + 0.15f);
    }

    [Fact]
    public void ALiftMovedByItsTransform_CarriesItToo()
    {
        var lift = Box(0f, -0.5f, 4f, 1f);
        lift.AddComponent<Rigidbody2D>().BodyType = RigidbodyType2D.Kinematic;
        var hero = Hero();
        _scene.Start();
        Run(0.2f);
        lift.AddComponent<Lift>();
        Run(1f);
        Assert.InRange(X(hero), 1.9f, 2.1f);
        Assert.InRange(Y(hero) - lift.Transform.Position.Y, 1.38f, 1.47f);
    }

    private sealed class Lift : Component
    {
        public override void FixedUpdate() => Transform.Position += new Vector3(2f, 1f, 0f) * Time.DeltaTime;
    }

    [Fact]
    public void ACeiling_EndsAJump()
    {
        Box(0f, -0.5f, 10f, 1f);
        Box(0f, 3f, 10f, 1f);
        var hero = Hero();
        _scene.Start();
        Run(0.2f);
        var top = 0f;
        hero.Jump();
        Run(0.14f, () => top = MathF.Max(top, Y(hero)));
        Assert.InRange(top, 1.5f, 1.61f);
        Assert.True(hero.Velocity.Y <= 0f);
        Run(0.4f);
        Assert.True(hero.IsGrounded);
    }

    [Fact]
    public void ItTakesASmallStep_BothWays_ButNotAHighOne()
    {
        Box(0f, -0.5f, 20f, 1f);
        Box(3f, 0f, 2f, 0.4f); // 0.2 high
        Box(7f, 0f, 2f, 1f); // 0.5 high
        var hero = Hero();
        _scene.Start();
        Run(0.1f);
        hero.Direction = Vector2.UnitX * 0.3f; // slowly, a hundredth or two a step
        var top = 0f;
        Run(3.8f, () =>
        {
            top = MathF.Max(top, Y(hero));
            Assert.True(hero.IsGrounded);
        });
        Assert.InRange(top, 1.1f, 1.14f);
        Assert.InRange(Y(hero), 0.9f, 0.93f);
        hero.Direction = Vector2.UnitX;
        Run(1f);
        Assert.InRange(X(hero), 5.5f, 5.7f);
    }

    [Fact]
    public void APlatformFromOneSide_LetsItUp_HoldsIt_AndLetsItDown()
    {
        Box(0f, -0.5f, 10f, 1f);
        Box(0f, 1.9f, 4f, 0.2f).GetComponent<BoxCollider2D>()!.OneWay = true;
        var hero = Hero();
        _scene.Start();
        Run(0.2f);
        hero.Jump();
        Run(1f);
        Assert.InRange(Y(hero), 2.9f, 2.93f);
        hero.Direction = -Vector2.UnitY;
        hero.Jump();
        Run(0.6f);
        Assert.InRange(Y(hero), 0.9f, 0.93f);
    }

    [Fact]
    public void Walls_AreSlidDown_AndJumpedOff()
    {
        Box(1.5f, 5f, 1f, 20f);
        var hero = Hero(0.5f, 8f);
        (hero.WallJumps, hero.Direction) = (true, Vector2.UnitX);
        _scene.Start();
        Run(0.5f);
        Assert.True(hero.IsOnWall);
        Assert.Equal(-hero.WallSlideSpeed, hero.Velocity.Y, 2);
        var y = Y(hero);
        hero.Jump(); // still held toward the wall
        Run(0.12f);
        Assert.True(X(hero) < 0.1f);
        Run(0.2f);
        Assert.True(Y(hero) > y + 1.5f);
    }

    [Fact]
    public void WithoutWallJumps_AWallIsNothingToHoldOn()
    {
        Box(1.5f, 5f, 1f, 20f);
        var hero = Hero(0.5f, 8f);
        hero.Direction = Vector2.UnitX;
        _scene.Start();
        Run(0.5f);
        hero.Jump();
        Run(0.05f);
        Assert.True(hero.Velocity.Y < -10f);
    }

    [Fact]
    public void ALadder_IsClimbedToTheTop_AndDownAgain()
    {
        Box(0f, -0.5f, 10f, 1f);
        Box(0f, 3.9f, 4f, 0.2f).GetComponent<BoxCollider2D>()!.OneWay = true;
        var ladder = _scene.CreateGameObject("Ladder");
        ladder.Transform.Position = new Vector3(0f, 2f, 0f);
        ladder.AddComponent<Ladder2D>();
        ladder.GetComponent<BoxCollider2D>()!.Size = new Vector2(1f, 4f);
        var hero = Hero();
        _scene.Start();
        Run(0.2f);
        Assert.False(hero.IsClimbing);
        hero.Direction = Vector2.UnitY;
        Run(0.5f);
        Assert.True(hero.IsClimbing);
        hero.Direction = Vector2.Zero;
        var y = Y(hero);
        Run(0.3f);
        Assert.Equal(y, Y(hero), 3); // holds on
        hero.Direction = Vector2.UnitY;
        Run(1.2f);
        Assert.Equal((false, true), (hero.IsClimbing, hero.IsGrounded));
        Assert.InRange(Y(hero), 4.9f, 4.94f);
        hero.Direction = -Vector2.UnitY;
        Run(0.3f);
        Assert.True(hero.IsClimbing);
        Run(1.3f);
        Assert.Equal((false, true), (hero.IsClimbing, hero.IsGrounded));
        Assert.InRange(Y(hero), 0.9f, 0.94f);

        hero.Direction = Vector2.UnitY;
        Run(0.4f);
        hero.Jump();
        Run(0.05f);
        Assert.False(hero.IsClimbing);
        Assert.True(hero.Velocity.Y > 5f);
    }

    [Fact]
    public void ALadderWithNothingAtItsTop_IsHeldOn()
    {
        Box(0f, -0.5f, 10f, 1f);
        var ladder = _scene.CreateGameObject("Ladder");
        ladder.Transform.Position = new Vector3(0f, 1.5f, 0f);
        ladder.AddComponent<Ladder2D>();
        ladder.GetComponent<BoxCollider2D>()!.Size = new Vector2(1f, 3f);
        var hero = Hero();
        _scene.Start();
        hero.Direction = Vector2.UnitY;
        Run(1.5f);
        Run(0.5f, () =>
        {
            Assert.True(hero.IsClimbing);
            Assert.InRange(Y(hero), 3.88f, 3.94f);
        });
    }

    [Fact]
    public void FromAbove_EveryWayIsAsFast_AndWallsAreSlidAlong()
    {
        var hero = Hero(0f, 0f, WalkerView2D.Top);
        hero.Jump();
        _scene.Start();
        hero.Direction = new Vector2(1f, 1f);
        Run(0.5f);
        Assert.Equal(hero.WalkSpeed, hero.Velocity.Magnitude, 3);
        var from = (Vector2)hero.Transform.Position;
        Run(1f);
        Assert.Equal(hero.WalkSpeed, Vector2.Distance(from, (Vector2)hero.Transform.Position), 1);

        Box(X(hero) + 1f, Y(hero), 1f, 40f);
        var y = Y(hero);
        Run(1f);
        Assert.True(Y(hero) > y + 3f); // along the wall
        hero.Direction = Vector2.Zero;
        Run(0.3f);
        Assert.Equal(Vector2.Zero, hero.Velocity);
    }

    [Theory]
    [InlineData(0f, false)]
    [InlineData(60f, true)]
    public void ACrate_IsPushed_OnlyWithForce(float force, bool moves)
    {
        Box(0f, -0.5f, 30f, 1f);
        var crate = Box(2f, 0.5f, 1f, 1f);
        crate.AddComponent<Rigidbody2D>();
        var hero = Hero();
        Body(hero).PushForce = force;
        _scene.Start();
        hero.Direction = Vector2.UnitX;
        Run(2f);
        Assert.Equal(moves, crate.Transform.Position.X > 3f);
        Assert.True(X(hero) < crate.Transform.Position.X - 0.85f);
        if (!moves)
        {
            Assert.Equal(2f, crate.Transform.Position.X, 1);
        }
    }

    [Fact]
    public void BetweenAPressAndTheFloor_ItSaysSo_Once()
    {
        Box(0f, -0.5f, 10f, 1f);
        var press = Box(0f, 3f, 4f, 1f);
        var body = press.AddComponent<Rigidbody2D>();
        body.BodyType = RigidbodyType2D.Kinematic;
        var hero = Hero();
        var squeezed = 0;
        Body(hero).Squeezed += () => squeezed++;
        _scene.Start();
        Run(0.2f);
        body.Velocity = new Vector2(0f, -1f);
        Run(0.65f);
        Assert.Equal(0, squeezed);
        Run(0.3f);
        Assert.Equal(1, squeezed);
    }

    [Fact]
    public void Coins_AndTriggers_NoticeIt()
    {
        Box(0f, -0.5f, 10f, 1f);
        var coin = Box(2f, 1f, 0.5f, 0.5f);
        coin.GetComponent<BoxCollider2D>()!.IsTrigger = true;
        coin.AddComponent<Pickup2D>();
        var hero = Hero();
        var bag = hero.GameObject.AddComponent<Inventory2D>();
        _scene.Start();
        hero.Direction = Vector2.UnitX;
        Run(0.7f);
        Assert.Equal(1, bag.Count("coin"));
        Assert.True(coin.IsDestroyed);
    }

    [Fact]
    public void AnAgent_WalksWithIt()
    {
        var hero = Hero(0f, 0f, WalkerView2D.Top);
        var agent = hero.GameObject.AddComponent<Agent2D>();
        agent.Speed = 4f;
        _scene.Start();
        Run(_step);
        Assert.True(agent.GoTo(new Vector2(3f, 2f)));
        Run(0.4f);
        Assert.InRange(hero.Velocity.Magnitude, 3.5f, 4.01f);
        Run(1.5f);
        Assert.InRange(Vector2.Distance((Vector2)hero.Transform.Position, new Vector2(3f, 2f)), 0f, 0.3f);
    }

    [Fact]
    public void WhatSomebodyElseMoves_StandsAside()
    {
        var hero = Hero(0f, 5f);
        _scene.Start();
        foreach (var part in hero.GameObject.Components.OfType<IGivesWay>().ToList())
        {
            part.GivesWay = true;
        }

        hero.Direction = Vector2.UnitX;
        Run(0.5f);
        Assert.Equal((0f, 5f), (X(hero), Y(hero)));
    }

    [Fact]
    public void AJumpPressedInAPause_DoesNotHappenAfterIt()
    {
        Box(0f, -0.5f, 10f, 1f);
        var hero = Hero();
        var jumped = false;
        hero.Jumped += () => jumped = true;
        _scene.Start();
        Run(0.2f);
        hero.UsesControls = true;
        _scene.TimeScale = 0f;
        hero.Jump();
        _frame++;
        _scene.Update(new FrameTime(0f, _step, _frame * _step, _frame * _step, _frame));
        _scene.TimeScale = 1f;
        Run(0.3f);
        Assert.False(jumped);
    }

    [Fact]
    public void AddingIt_AddsWhatItNeeds_AndItIsSaved()
    {
        var hero = Hero();
        Assert.NotNull(hero.GetComponent<CapsuleCollider2D>());
        (hero.View, hero.JumpHeight, hero.Jumps, hero.WallJumps, hero.JumpAction) = (WalkerView2D.Top, 4f, 2, true, "hop");
        (Body(hero).SlopeLimit, Body(hero).StepOffset, Body(hero).PushForce) = (30f, 0.4f, 12f);
        var serializer = new SceneSerializer(Physics2DComponents.Register(World2DComponents.Register(ComponentRegistry.CreateDefault())));
        var copy = serializer.Deserialize(serializer.Serialize(_scene)).Scene;
        var walker = copy.FindObjectsOfType<Walker2D>().Single();
        Assert.Equal((WalkerView2D.Top, 4f, 2, true, "hop", false), (walker.View, walker.JumpHeight, walker.Jumps, walker.WallJumps, walker.JumpAction, walker.UsesControls));
        Assert.Equal((30f, 0.4f, 12f), (Body(walker).SlopeLimit, Body(walker).StepOffset, Body(walker).PushForce));
        Assert.Single(walker.GameObject.Components.OfType<CapsuleCollider2D>());
    }
}
