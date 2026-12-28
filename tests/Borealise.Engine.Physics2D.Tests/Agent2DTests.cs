// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Xunit;

namespace Borealise.Engine.Physics2D.Tests;

/// <summary>Finding the way, joints and platforms, run as in a game.</summary>
public sealed class Agent2DTests
{
    private const float Step = 1f / 60f;
    private long _frame;

    private void Run(Scene scene, float seconds, Action? each = null)
    {
        for (var i = 0; i < seconds * 60; i++)
        {
            _frame++;
            scene.FixedUpdate(Step);
            scene.Update(new FrameTime(Step, Step, _frame * Step, _frame * Step, _frame));
            each?.Invoke();
        }
    }

    private static GameObject At(Scene scene, string name, float x, float y)
    {
        var made = scene.CreateGameObject(name);
        made.Transform.Position = new Vector3(x, y, 0f);
        return made;
    }

    /// <summary>A room 12 x 9 with a wall down the middle that is open at the top only.</summary>
    private static (Scene Scene, Tilemap Walls) Room()
    {
        var scene = new Scene { RethrowScriptExceptions = true };
        var walls = scene.CreateGameObject("Walls").AddComponent<Tilemap>();
        for (var x = 0; x < 12; x++)
        {
            for (var y = 0; y < 9; y++)
            {
                if (x is 0 or 11 || y is 0 or 8 || (x == 5 && y < 7))
                {
                    walls.SetTile(x, y, 0);
                }
            }
        }

        walls.GameObject.AddComponent<TilemapCollider2D>();
        return (scene, walls);
    }

    [Fact]
    public void TheWay_GoesAroundWalls_AndCutsNoCorner()
    {
        var (_, walls) = Room();
        bool Blocked(int x, int y) => walls.GetTile(x, y) >= 0 || x < 0 || y < 0 || x > 11 || y > 8;
        var way = TilePath.Find((2, 1), (8, 1), Blocked);
        Assert.Equal(((2, 1), (8, 1)), (way[0], way[^1]));
        Assert.Contains((5, 7), way);
        Assert.All(way, c => Assert.False(Blocked(c.X, c.Y)));
        Assert.All(way.Zip(way.Skip(1)), s => Assert.False(Blocked(s.First.X, s.Second.Y) || Blocked(s.Second.X, s.First.Y)));
        Assert.Empty(TilePath.Find((2, 1), (0, 0), Blocked)); // into a wall
        Assert.Equal((1, 1), TilePath.Find((2, 1), (0, 0), Blocked, near: true)[^1]);
        Assert.False(TilePath.IsClear(new Vector2(2.5f, 1.5f), new Vector2(8.5f, 1.5f), Blocked));
        Assert.True(TilePath.IsClear(new Vector2(1.5f, 1.5f), new Vector2(4.5f, 6.5f), Blocked));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAgent_ChasesAroundTheWall_AndGoesWhereItIsSent(bool body)
    {
        var (scene, walls) = Room();
        var player = At(scene, "Player", 8.5f, 1.5f);
        var hunter = At(scene, "Hunter", 2.5f, 1.5f);
        if (body)
        {
            var rigid = hunter.AddComponent<Rigidbody2D>();
            (rigid.GravityScale, rigid.FixedRotation) = (0f, true);
            hunter.AddComponent<CircleCollider2D>().Radius = 0.3f;
        }

        var agent = hunter.AddComponent<Agent2D>();
        (agent.Task, agent.Target, agent.Speed, agent.StopDistance, agent.Sight) = (AgentTask.Chase, player, 4f, 0.8f, 20f);
        scene.Start();
        Run(scene, 6f, () => Assert.True(walls.GetTile((int)hunter.Transform.Position.X, (int)hunter.Transform.Position.Y) < 0, "it is in a wall"));
        Assert.InRange(Vector3.Distance(hunter.Transform.Position, player.Transform.Position), 0f, 1f);
        Assert.False(agent.IsMoving);
        Assert.True(agent.Noticed);

        agent.NeedsToSee = true;
        player.Transform.Position = new Vector3(2.5f, 1.5f, 0f);
        Run(scene, 0.2f);
        Assert.False(agent.Noticed);

        agent.Task = AgentTask.Wait;
        var arrived = 0;
        agent.Arrived += _ => arrived++;
        Assert.True(agent.GoTo(new Vector2(9.5f, 6.5f)));
        Run(scene, 3f);
        Assert.Equal(1, arrived);
        Assert.InRange(Vector2.Distance((Vector2)hunter.Transform.Position, new Vector2(9.5f, 6.5f)), 0f, 0.8f); // its StopDistance
        Assert.False(agent.GoTo(new Vector2(30f, 30f)));
    }

    [Fact]
    public void AnAgent_WalksAroundCrates_AndThroughADoorOnlyWhenItIsOpen()
    {
        var (scene, walls) = Room();
        walls.SetTile(5, 3, -1); // a doorway in the wall
        var door = At(scene, "Door", 5.5f, 3.5f);
        door.AddComponent<BoxCollider2D>().Size = new Vector2(0.2f, 1f);
        walls.SetTile(5, 7, 0); // and no other way
        var crate = At(scene, "Crate", 2.5f, 3.5f);
        crate.AddComponent<BoxCollider2D>();
        var agent = At(scene, "Agent", 1.5f, 3.5f).AddComponent<Agent2D>();
        agent.Speed = 4f;
        scene.Start();
        Run(scene, 0.1f);
        Assert.False(agent.GoTo(new Vector2(8.5f, 3.5f)));

        door.Transform.Position = new Vector3(5.5f, 5.5f, 0f); // slid into the wall
        Run(scene, 0.1f);
        Assert.True(agent.GoTo(new Vector2(8.5f, 3.5f)));
        Run(scene, 4f, () => Assert.True(MathF.Abs(agent.Transform.Position.X - 2.5f) > 0.6f || MathF.Abs(agent.Transform.Position.Y - 3.5f) > 0.6f, "it is in the crate"));
        Assert.InRange(Vector2.Distance((Vector2)agent.Transform.Position, new Vector2(8.5f, 3.5f)), 0f, 0.2f);
    }

    [Fact]
    public void ALevelOfBoxes_NeedsNoTiles_AndAShutDoorHides()
    {
        var scene = new Scene { RethrowScriptExceptions = true };
        var wall = At(scene, "Wall", 4f, 0f);
        wall.AddComponent<BoxCollider2D>().Size = new Vector2(0.1f, 6f);
        var player = At(scene, "Player", 8f, 0f);
        player.AddComponent<CircleCollider2D>();
        var agent = At(scene, "Agent", 0f, 0f).AddComponent<Agent2D>();
        (agent.Task, agent.Target, agent.Speed, agent.Sight, agent.StopDistance, agent.NeedsToSee) = (AgentTask.Chase, player, 4f, 20f, 1f, true);
        scene.Start();
        Run(scene, 0.5f);
        Assert.False(agent.Noticed);

        agent.NeedsToSee = false;
        Run(scene, 5f, () => Assert.True(MathF.Abs(agent.Transform.Position.X - 4f) > 0.2f || MathF.Abs(agent.Transform.Position.Y) > 3f, "it is in the wall"));
        Assert.InRange(Vector3.Distance(agent.Transform.Position, player.Transform.Position), 0f, 1.1f);
    }

    [Fact]
    public void AHinge_KeepsItsZero_WhenItsMotorOrItsBodyChanges()
    {
        var scene = new Scene { RethrowScriptExceptions = true };
        var body = At(scene, "Door", 0f, 0f).AddComponent<Rigidbody2D>();
        body.GravityScale = 0f;
        body.GameObject.AddComponent<BoxCollider2D>().Size = new Vector2(2f, 0.2f);
        var hinge = body.GameObject.AddComponent<HingeJoint2D>();
        (hinge.UseLimits, hinge.LowerAngle, hinge.UpperAngle, hinge.MotorTorque, hinge.MotorSpeed) = (true, 0f, 60f, 100f, 180f);
        scene.Start();
        for (var i = 0; i < 4; i++)
        {
            Run(scene, 1f);
            Assert.InRange(body.Transform.Rotation2D, 57f, 63f); // not 60 more each time
            hinge.MotorSpeed += 1f;
            body.GravityScale = i % 2 == 0 ? 0.01f : 0f;
        }

        hinge.MotorSpeed = -180f;
        Run(scene, 1f);
        Assert.InRange(body.Transform.Rotation2D, -3f, 3f);
    }

    [Fact]
    public void APatrol_VisitsItsPoints_InTurn()
    {
        var (scene, _) = Room();
        var agent = At(scene, "Guard", 1.5f, 1.5f).AddComponent<Agent2D>();
        (agent.Task, agent.Points, agent.Speed, agent.RestSeconds) = (AgentTask.Patrol, [At(scene, "A", 3.5f, 1.5f), At(scene, "B", 3.5f, 5.5f)], 4f, 0.1f);
        scene.Start();
        var visited = new List<float>();
        agent.Arrived += a => visited.Add(a.Transform.Position.Y > 3f ? 6f : 2f);
        Run(scene, 4f);
        Assert.Equal([2f, 6f, 2f], visited.Take(3));
    }

    [Fact]
    public void Joints_HoldSwingAndComeBack()
    {
        var scene = new Scene { RethrowScriptExceptions = true };
        Rigidbody2D Ball(string name, float x, float y)
        {
            var body = At(scene, name, x, y).AddComponent<Rigidbody2D>();
            body.GameObject.AddComponent<CircleCollider2D>().Radius = 0.2f;
            return body;
        }

        var swing = Ball("Swing", 2f, 0f);
        var hinge = swing.GameObject.AddComponent<HingeJoint2D>();
        hinge.Anchor = new Vector2(-2f, 0f); // hangs at the world's middle
        var hook = Ball("Hook", 10f, 5f);
        hook.BodyType = RigidbodyType2D.Static;
        var load = Ball("Load", 10f, 4f);
        var rope = load.GameObject.AddComponent<RopeJoint2D>();
        (rope.ConnectedBody, rope.Length) = (hook, 3f);
        var bob = Ball("Bob", 20f, 0f);
        var spring = bob.GameObject.AddComponent<SpringJoint2D>();
        (spring.ConnectedAnchor, spring.Distance, spring.DampingRatio) = (new Vector2(20f, 3f), 2f, 1f);
        var wheel = Ball("Wheel", 30f, 0f);
        var motor = wheel.GameObject.AddComponent<HingeJoint2D>();
        (motor.MotorSpeed, motor.MotorTorque) = (90f, 100f);
        scene.Start();

        var lowest = 0f;
        Run(scene, 2f, () => lowest = MathF.Min(lowest, swing.Transform.Position.Y));
        Assert.InRange(((Vector2)swing.Transform.Position).Magnitude, 1.9f, 2.1f);
        Assert.InRange(lowest, -2.1f, -1.8f);
        Assert.InRange(load.Transform.Position.Y, 1.9f, 2.1f); // fell until the rope was tight
        Assert.InRange(bob.Transform.Position.Y, 0.8f, 1.1f);
        Assert.InRange(wheel.Transform.Position.Y, -0.1f, 0.1f);
        Assert.InRange(MathF.Abs(wheel.AngularVelocity), 80f, 100f);

        rope.Enabled = false; // cut
        Run(scene, 1f);
        Assert.True(load.Transform.Position.Y < -1f);
        load.Transform.Position = new Vector3(10f, 4f, 0f);
        load.GravityScale = 1.5f; // the body is built again, and the joint with it
        rope.Enabled = true;
        load.Velocity = Vector2.Zero;
        Run(scene, 2f);
        Assert.InRange(load.Transform.Position.Y, 1.8f, 2.1f);
    }

    [Fact]
    public void APlatform_GoesToAndFro()
    {
        var scene = new Scene { RethrowScriptExceptions = true };
        var platform = At(scene, "Platform", 0f, 0f);
        platform.AddComponent<Rigidbody2D>().BodyType = RigidbodyType2D.Kinematic;
        platform.AddComponent<BoxCollider2D>();
        platform.AddComponent<MovingPlatform2D>().Travel = new Vector2(2f, 0f);
        scene.Start();
        var (left, right) = (9f, -9f);
        Run(scene, 5f, () => (left, right) = (MathF.Min(left, platform.Transform.Position.X), MathF.Max(right, platform.Transform.Position.X)));
        Assert.InRange(left, -0.05f, 0.05f);
        Assert.InRange(right, 1.95f, 2.05f);
    }

    [Fact]
    public void AnAgentSentWhereThereIsNoWay_GoesOnWithItsTask_AndDecorationIsNoWall()
    {
        var (scene, walls) = Room();
        walls.SetTile(3, 1, 7); // grass
        walls.GetComponent<TilemapCollider2D>()!.IgnoredTiles = [7];
        var agent = At(scene, "Guard", 1.5f, 1.5f).AddComponent<Agent2D>();
        (agent.Task, agent.Points, agent.Speed, agent.RestSeconds) = (AgentTask.Patrol, [At(scene, "A", 4.5f, 1.5f)], 4f, 0.1f);
        scene.Start();
        Assert.False(agent.GoTo(new Vector2(40f, 40f)));
        var highest = 0f;
        Run(scene, 2f, () => highest = MathF.Max(highest, agent.Transform.Position.Y));
        Assert.Equal(4.5f, agent.Transform.Position.X, 0.3f);
        Assert.InRange(highest, 1.4f, 1.6f); // straight over the grass
    }
}
