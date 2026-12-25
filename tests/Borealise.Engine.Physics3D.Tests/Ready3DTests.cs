// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Physics3D.Tests;

/// <summary>The ready parts for 3D games: somebody who walks, the camera behind them, somebody who finds the way.</summary>
public sealed class Ready3DTests
{
    private const float Step = 1f / 60f;
    private readonly Scene _scene = new("Yard") { RethrowScriptExceptions = true, Input = new InputState() };
    private double _time;
    private long _frame;

    [Fact]
    public void AWalker_GoesWhereTheCameraLooks_JumpsAndRidesAPlatform()
    {
        Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
        var (walker, view) = Walker(Vector3.Zero);
        var landed = 0;
        walker.Landed += _ => landed++;
        _scene.Start();
        Frames(20);
        Assert.True(walker.IsGrounded);

        Frames(60, Key.W);
        Assert.InRange(walker.Transform.Position.Z, -4.7f, -3.5f);
        view.Yaw = 90f; // looks along -X now, and so W goes there
        var before = walker.Transform.Position;
        Frames(60, Key.W, Key.ShiftLeft);
        Assert.InRange(walker.Transform.Position.X - before.X, -7.6f, -6f);
        Assert.Equal(before.Z, walker.Transform.Position.Z, 0.6f); // it still had some way on
        Assert.True(Vector3.Dot(walker.Transform.Forward, new Vector3(-1f, 0f, 0f)) > 0.99f);

        Frames(10);
        var top = 0f;
        for (var i = 0; i < 60; i++)
        {
            Frames(1, i == 0 ? [Key.Space] : []);
            top = MathF.Max(top, walker.Transform.Position.Y);
        }

        Assert.InRange(top, 1.1f, 1.4f);
        Assert.True(walker.IsGrounded);
        Assert.Equal(1, landed);

        var ferry = Box("Ferry", new Vector3(10f, 0.1f, 10f), new Vector3(3f, 0.2f, 3f));
        ferry.AddComponent<Rigidbody>().BodyType = RigidbodyType.Kinematic;
        var platform = ferry.AddComponent<MovingPlatform3D>();
        (platform.Travel, platform.Speed) = (new Vector3(4f, 0f, 0f), 2f);
        walker.Teleport(new Vector3(10f, 0.25f, 10f));
        Frames(90);
        Assert.InRange(ferry.Transform.Position.X, 12.5f, 13.5f);
        Assert.Equal(ferry.Transform.Position.X, walker.Transform.Position.X, 0.3f);
    }

    [Fact]
    public void TheCamera_TurnsWithTheMouse_StaysBeforeWalls_AndLetsTheCursorGo()
    {
        Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
        Box("Wall", new Vector3(0f, 2f, 3f), new Vector3(20f, 6f, 1f)); // behind, its face at z = 2.5
        var (walker, view) = Walker(Vector3.Zero);
        view.Pitch = 0f;
        _scene.Start();
        Frames(10);
        Assert.InRange(view.Transform.Position.Z, 2.1f, 2.45f);
        Assert.Equal(1.6f, view.Transform.Position.Y, 0.1f);
        Assert.True(_scene.Input!.MouseIsHeld);

        Frames(1, input => input.AddMouseMove(new Vector2(100f, -50f)));
        Assert.Equal((348f, 6f), (view.Yaw, view.Pitch)); // to the right and up
        Frames(400, input => input.AddMouseMove(new Vector2(0f, -50f)));
        Assert.Equal(view.MaxPitch, view.Pitch);

        _scene.Input.NeedPointer();
        Assert.False(_scene.Input.MouseIsHeld);
        _scene.TimeScale = 0f;
        Frames(2);
        Assert.False(_scene.Input.MouseLocked);
        _scene.TimeScale = 1f;

        view.Distance = 0f;
        Frames(30, Key.D);
        Assert.Equal(walker.Transform.Position + view.Offset, view.Transform.Position);
        Assert.True(Vector3.Dot(walker.Transform.Forward, view.Forward) > 0.999f);
    }

    [Fact]
    public void AnAgent_FindsTheWay_UpStairsAndOverABridge()
    {
        // Two floors: stairs lead up in the east, a bridge back over the yard, a wall with one gap in it below.
        Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
        Box("Wall", new Vector3(-3f, 1f, 0f), new Vector3(20f, 2f, 0.5f)); // from x = -13 to 7
        for (var i = 0; i < 10; i++)
        {
            Box($"Step {i}", new Vector3(12f, 0.15f * (i + 1), -4f - (i * 0.5f)), new Vector3(2f, 0.3f * (i + 1), 0.5f));
        }

        Box("Landing", new Vector3(12f, 2.9f, -10.5f), new Vector3(3f, 0.2f, 4f)); // its top at 3
        Box("Bridge", new Vector3(3f, 2.9f, -11f), new Vector3(16f, 0.2f, 2f));
        var agent = Agent(new Vector3(-8f, 0f, 5f), character: true);
        var (arrived, lost) = (0, 0);
        agent.Arrived += _ => arrived++;
        agent.NoWay += _ => lost++;
        _scene.Start();
        In(() => agent.GoTo(new Vector3(-4f, 3f, -11f)));
        var highest = 0f;
        for (var i = 0; i < 60 * 40 && arrived == 0; i++)
        {
            Frames(1);
            highest = MathF.Max(highest, agent.Transform.Position.Y);
        }

        Assert.True(arrived == 1, $"{agent.Transform.Position}, {agent.Way.Count} to go, {lost} lost, highest {highest}");
        Assert.InRange(agent.Transform.Position.Y, 2.8f, 3.2f);

        In(() => agent.GoTo(new Vector3(0f, 8f, 0f))); // nothing is there
        Until(() => lost == 1);
        Assert.False(agent.IsMoving);

        In(() => agent.GoTo(new Vector3(-4f, 0f, -11f))); // straight below: back the whole way, not down the side
        Frames(120);
        Assert.InRange(agent.Transform.Position.Y, 2.8f, 3.2f);
        Until(() => arrived == 2);
        Assert.InRange(agent.Transform.Position.Y, -0.1f, 0.2f);
    }

    [Fact]
    public void AnAgent_ChasesWhomItSees_AndWalksWithAWalker()
    {
        Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
        var wall = Box("Wall", new Vector3(0f, 1.5f, 0f), new Vector3(6f, 3f, 0.5f));
        var target = _scene.CreateGameObject("Target");
        target.Transform.Position = new Vector3(0f, 0f, -4f);
        var agent = Agent(new Vector3(0f, 0f, 4f), character: false);
        (agent.Task, agent.Target) = (AgentTask.Chase, target);
        var walker = agent.GameObject.AddComponent<Walker3D>();
        _scene.Start();
        Frames(60);
        Assert.False(agent.Noticed);

        target.Transform.Position = new Vector3(6f, 0f, -1f);
        Frames(60);
        Assert.True(agent.Noticed && !walker.UsesControls);
        target.Transform.Position = new Vector3(4f, 0f, 3f);
        Until(() => Vector3.Distance(agent.Transform.Position, target.Transform.Position) < 0.6f);
        ((IGivesWay)agent).GivesWay = ((IGivesWay)walker).GivesWay = true; // its owner is on another computer
        var here = agent.Transform.Position;
        target.Transform.Position = Vector3.Zero;
        Frames(30, Key.W);
        Assert.Equal(here, agent.Transform.Position);
        Assert.NotNull(wall);
    }

    private GameObject Box(string name, Vector3 at, Vector3 size)
    {
        var box = _scene.CreateGameObject(name);
        box.Transform.Position = at;
        box.AddComponent<BoxCollider>().Size = size;
        return box;
    }

    private (Walker3D Walker, CameraFollow3D View) Walker(Vector3 at)
    {
        var walker = _scene.CreateGameObject("Walker");
        walker.Transform.Position = at;
        var camera = _scene.CreateGameObject("Camera");
        camera.AddComponent<Camera>().Projection = CameraProjection.Perspective;
        var view = camera.AddComponent<CameraFollow3D>();
        view.Target = walker;
        return (walker.AddComponent<Walker3D>(), view);
    }

    private Agent3D Agent(Vector3 at, bool character)
    {
        var agent = _scene.CreateGameObject("Agent");
        agent.Transform.Position = at;
        if (character)
        {
            agent.AddComponent<CharacterController>();
        }

        return agent.AddComponent<Agent3D>();
    }

    private void In(Action action) => _scene.RunGameCode(action, "test", "test", "test");

    private void Until(Func<bool> done)
    {
        for (var i = 0; i < 60 * 40 && !done(); i++)
        {
            Frames(1);
        }

        Assert.True(done());
    }

    private void Frames(int count, params Key[] keys) => Frames(count, null, keys);

    private void Frames(int count, Action<InputState>? more, params Key[] keys)
    {
        for (var i = 0; i < count; i++)
        {
            var input = _scene.Input!;
            input.BeginFrame();
            foreach (var key in new[] { Key.W, Key.D, Key.Space, Key.ShiftLeft })
            {
                input.SetKey(key, keys.Contains(key));
            }

            more?.Invoke(input);
            _time += Step;
            if (_scene.TimeScale > 0f)
            {
                _scene.FixedUpdate(Step);
            }

            _scene.Update(new FrameTime(Step * _scene.TimeScale, Step, _time, _time, ++_frame));
        }
    }
}
