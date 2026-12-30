// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.PhysicsTests;

public class LayersAndQueriesTests
{
    private const float Step = 1f / 60f;

    private sealed class Recorder : Component, ICollisionHandler2D, ITriggerHandler2D
    {
        public List<string> Events { get; } = [];

        public Action? OnEnter { get; set; }

        public void OnCollisionEnter2D(Collision2D collision)
        {
            Events.Add("enter " + collision.GameObject.Name);
            OnEnter?.Invoke();
        }

        public void OnCollisionExit2D(Collision2D collision) => Events.Add("exit " + collision.GameObject.Name);
    }

    [Fact]
    public void Questions_AreKeptOnlyWhileSomebodyLooks_AndForAMoment()
    {
        var scene = NewScene();
        Box(scene, "Wall", new Vector2(5, 0), Vector2.One);
        scene.Start();
        var world = PhysicsWorld2D.For(scene);
        _ = world.Raycast(Vector2.Zero, Vector2.Right, 9f);
        Assert.Empty(world.Queries);

        world.KeepsQueries = true;
        _ = world.Raycast(Vector2.Zero, Vector2.Right, 9f);
        _ = world.CircleCast(Vector2.Zero, 0.5f, Vector2.Left, 3f);
        world.OverlapBox(new Vector2(5, 0), Vector2.One, 30f, []);
        Assert.Equal([(true, 4.5f), (false, 3f), (true, 0f)], world.Queries.Select(q => (q.Found, MathF.Round(q.Length, 2))));
        Assert.Equal((Vector2.One, 30f, false), (world.Queries[2].Size, world.Queries[2].Angle, world.Queries[2].IsCircle));
        for (var i = 0; i < PhysicsWorld2D.QueriesStay; i++)
        {
            scene.FixedUpdate(Step);
        }

        Assert.Equal(3, world.Queries.Count);
        scene.FixedUpdate(Step);
        Assert.Empty(world.Queries);
        for (var i = 0; i < 2000; i++)
        {
            _ = world.Raycast(Vector2.Zero, Vector2.Right, 9f);
        }

        Assert.InRange(world.Queries.Count, 100, 512);
        world.KeepsQueries = false;
        Assert.Empty(world.Queries);
    }

    private static Scene NewScene() => new() { RethrowScriptExceptions = true };

    private static T Solid<T>(Scene scene, string name, Vector2 position, RigidbodyType2D? body, Action<T> set)
        where T : Collider2D, new()
    {
        var go = scene.CreateGameObject(name);
        go.Transform.Position = position;
        var collider = go.AddComponent<T>();
        set(collider);
        if (body is { } type)
        {
            go.AddComponent<Rigidbody2D>().BodyType = type;
        }

        return collider;
    }

    private static BoxCollider2D Box(Scene scene, string name, Vector2 position, Vector2 size, RigidbodyType2D? body = null) =>
        Solid<BoxCollider2D>(scene, name, position, body, b => b.Size = size);

    private static void Simulate(Scene scene, float seconds)
    {
        for (var t = 0f; t < seconds - 1e-4f; t += Step)
        {
            scene.FixedUpdate(Step);
        }
    }

    private static float Y(Component component) => component.Transform.Position.Y;

    [Fact]
    public void LayersThatIgnoreEachOther_PassThrough_AndCollideAgain()
    {
        var scene = NewScene();
        scene.PhysicsLayers = new PhysicsLayers(["", "Ground", "Ghosts"], [(1, 2)]);
        Box(scene, "Floor", Vector2.Zero, new Vector2(20f, 1f)).Layer = 1;
        var ghost = Box(scene, "Ghost", new Vector2(-2f, 2f), Vector2.One, RigidbodyType2D.Dynamic);
        ghost.Layer = 2;
        var crate = Box(scene, "Crate", new Vector2(2f, 2f), Vector2.One, RigidbodyType2D.Dynamic);
        scene.Start();
        Simulate(scene, 1.5f);
        Assert.True(Y(ghost) < -2f);
        Assert.Equal(1f, Y(crate), 0.05f);

        scene.PhysicsLayers.Ignore(0, 1); // wakes what rests and lets it fall
        Simulate(scene, 1f);
        Assert.True(Y(crate) < 0f);
    }

    [Fact]
    public void ALayerChangedWhileRunning_TakesEffectAtOnce()
    {
        var scene = NewScene();
        scene.PhysicsLayers = new PhysicsLayers(["", "Ghosts"], [(0, 1)]);
        Box(scene, "Floor", Vector2.Zero, new Vector2(20f, 1f));
        var crate = Box(scene, "Crate", new Vector2(0f, 1f), Vector2.One, RigidbodyType2D.Dynamic);
        scene.Start();
        Simulate(scene, 0.5f);
        Assert.True(crate.AttachedRigidbody!.IsTouching());
        crate.Layer = 1;
        Simulate(scene, 1f);
        Assert.True(Y(crate) < 0f);
    }

    [Fact]
    public void Layers_AreFoundByName_AndAnUnknownOneIsAnError()
    {
        var layers = new PhysicsLayers(["", "Ground", " Crates "], []);
        Assert.Equal(0b110u, layers.Mask("Ground", "Crates"));
        Assert.Equal(0, layers["Default"]);
        Assert.Contains("Ground, Crates", Assert.Throws<ArgumentException>(() => layers.Mask("Wall")).Message);
        Assert.Throws<ArgumentException>(() => layers[""]);
        Assert.Throws<ArgumentOutOfRangeException>(() => layers.Ignore(0, 32));
    }

    [Fact]
    public void SettingsChangedWhileRunning_KeepTheContactsAndTheForce()
    {
        var scene = NewScene();
        Box(scene, "Floor", Vector2.Zero, new Vector2(40f, 1f)).Friction = 0f;
        var crate = Box(scene, "Crate", new Vector2(0f, 1f), Vector2.One, RigidbodyType2D.Dynamic);
        var recorder = crate.GameObject.AddComponent<Recorder>();
        scene.Start();
        Simulate(scene, 0.5f);
        var body = crate.AttachedRigidbody!;
        body.AddForce(new Vector2(60f, 0f));
        (body.GravityScale, body.LinearDamping, body.AngularDamping, body.FixedRotation, body.Continuous) = (2f, 0.1f, 0.1f, true, true);
        (crate.Friction, crate.Bounciness) = (0f, 0f);
        Simulate(scene, Step);
        Assert.True(body.Velocity.X > 0.5f);
        Assert.Equal(["enter Floor"], recorder.Events);

        var mass = body.Mass;
        crate.Density *= 3f;
        Assert.Equal(mass * 3f, body.Mass, 0.01f);
    }

    [Fact]
    public void Overlaps_FindEachColliderOnce_ByLayer_AndTriggersOnlyWhenAsked()
    {
        var scene = NewScene();
        var near = Box(scene, "Near", new Vector2(1f, 0f), Vector2.One);
        var other = Box(scene, "Other", new Vector2(-1f, 0f), Vector2.One);
        other.Layer = 3;
        var trigger = Box(scene, "Trigger", new Vector2(0f, 1f), Vector2.One);
        trigger.IsTrigger = true;
        Box(scene, "Far", new Vector2(9f, 0f), Vector2.One);
        scene.Start();
        var world = PhysicsWorld2D.For(scene);
        var found = new List<Collider2D> { near };
        world.OverlapCircle(Vector2.Zero, 1f, found);
        Assert.Equal(["Near", "Other"], found.Select(c => c.GameObject.Name).Order());
        world.OverlapCircle(Vector2.Zero, 1f, found, 1u << 3);
        Assert.Same(other, Assert.Single(found));
        world.OverlapCircle(Vector2.Zero, 1f, found, triggers: true);
        Assert.Equal(3, found.Count);
        world.OverlapBox(new Vector2(0f, 0f), new Vector2(6f, 0.1f), 90f, found, triggers: true);
        Assert.Same(trigger, Assert.Single(found));
        world.OverlapCircle(new Vector2(1.2f, 0.2f), 0f, found);
        Assert.Same(near, Assert.Single(found));
    }

    [Fact]
    public void Casts_GiveTheClosest_AllInOrder_AndMovedShapes()
    {
        var scene = NewScene();
        var first = Box(scene, "First", new Vector2(3f, 0f), Vector2.One);
        first.Layer = 1;
        var second = Box(scene, "Second", new Vector2(6f, 0f), Vector2.One);
        scene.Start();
        var world = PhysicsWorld2D.For(scene);
        Assert.Same(first, world.Raycast(Vector2.Zero, Vector2.Right, 20f)!.Collider);
        Assert.Same(second, world.Raycast(Vector2.Zero, Vector2.Right, 20f, ~2u)!.Collider);
        Assert.Equal(["First", "Second"], world.RaycastAll(Vector2.Zero, Vector2.Right, 20f).Select(h => h.Collider.GameObject.Name));
        Assert.Null(world.Raycast(new Vector2(0f, 0.7f), Vector2.Right, 20f));
        var circle = world.CircleCast(new Vector2(0f, 0.7f), 0.5f, Vector2.Right, 20f);
        Assert.Same(first, circle!.Collider);
        Assert.InRange(circle.Distance, 2f, 2.5f);
        var box = world.BoxCast(Vector2.Zero, Vector2.One, 0f, Vector2.Right, 20f);
        Assert.Equal(2f, box!.Distance, 0.05f);
        Assert.Same(second, world.CircleCast(new Vector2(3f, 0f), 0.2f, Vector2.Right, 20f)!.Collider); // starts in the first
    }

    [Fact]
    public void OneWay_LetsThroughFromBelow_HoldsFromAbove_AndDropsOnWish()
    {
        var scene = NewScene();
        Box(scene, "Floor", new Vector2(0f, -3f), new Vector2(20f, 1f));
        Box(scene, "Platform", Vector2.Zero, new Vector2(6f, 0.5f)).OneWay = true;
        var player = Solid<CapsuleCollider2D>(scene, "Player", new Vector2(0f, -1.6f), RigidbodyType2D.Dynamic, c => c.Size = new Vector2(0.8f, 1.8f));
        var body = player.AttachedRigidbody!;
        body.FixedRotation = true;
        scene.Start();
        Simulate(scene, 0.2f);
        body.Velocity = new Vector2(0f, 9f);
        var highest = -9f;
        for (var i = 0; i < 180; i++)
        {
            Simulate(scene, Step);
            highest = MathF.Max(highest, Y(player));
        }

        Assert.True(highest > 1.5f);
        Assert.Equal(1.15f, Y(player), 0.05f); // 0.25 for the platform, 0.9 for the player
        body.DropThrough();
        Simulate(scene, 1.5f);
        Assert.Equal(-1.6f, Y(player), 0.05f);
    }

    [Fact]
    public void OneWay_JumpThatEndsHalfWay_FallsBack()
    {
        var scene = NewScene();
        Box(scene, "Floor", new Vector2(0f, -3f), new Vector2(20f, 1f));
        Box(scene, "Platform", Vector2.Zero, new Vector2(6f, 0.5f)).OneWay = true;
        var crate = Box(scene, "Crate", new Vector2(0f, -2f), Vector2.One, RigidbodyType2D.Dynamic);
        scene.Start();
        Simulate(scene, 0.1f);
        crate.AttachedRigidbody!.Velocity = new Vector2(0f, 6.3f);
        var highest = -9f;
        for (var i = 0; i < 150; i++)
        {
            Simulate(scene, Step);
            highest = MathF.Max(highest, Y(crate));
        }

        Assert.InRange(highest, -0.4f, 0.6f);
        Assert.Equal(-2f, Y(crate), 0.05f);
    }

    [Fact]
    public void OneWay_RaysSeeItFromItsTopOnly()
    {
        var scene = NewScene();
        Box(scene, "Platform", Vector2.Zero, new Vector2(6f, 0.5f)).OneWay = true;
        scene.Start();
        var world = PhysicsWorld2D.For(scene);
        Assert.NotNull(world.Raycast(new Vector2(0f, 2f), Vector2.Down, 5f));
        Assert.Null(world.Raycast(new Vector2(0f, -2f), Vector2.Up, 5f));
    }

    [Fact]
    public void Capsule_StandsOnItsRoundEnd_AndLiesWhenItIsWide()
    {
        var scene = NewScene();
        Box(scene, "Floor", Vector2.Zero, new Vector2(20f, 1f));
        var tall = Solid<CapsuleCollider2D>(scene, "Tall", new Vector2(-3f, 2f), RigidbodyType2D.Dynamic, c => c.Size = new Vector2(0.8f, 2f));
        tall.AttachedRigidbody!.FixedRotation = true;
        var wide = Solid<CapsuleCollider2D>(scene, "Wide", new Vector2(3f, 2f), RigidbodyType2D.Dynamic, c => c.Size = new Vector2(2f, 0.8f));
        var round = Solid<CapsuleCollider2D>(scene, "Round", new Vector2(0f, 2f), RigidbodyType2D.Dynamic, c => c.Size = Vector2.One);
        scene.Start();
        Simulate(scene, 2f);
        Assert.Equal(1.5f, Y(tall), 0.05f);
        Assert.Equal(0.9f, Y(wide), 0.05f);
        Assert.Equal(1f, Y(round), 0.05f);
    }

    [Fact]
    public void KinematicMovedByCode_PushesWhatIsInItsWay_AndTeleportsWhenTold()
    {
        var scene = NewScene();
        Box(scene, "Floor", Vector2.Zero, new Vector2(40f, 1f));
        var crate = Box(scene, "Crate", new Vector2(2f, 1f), Vector2.One, RigidbodyType2D.Dynamic);
        var pusher = Box(scene, "Pusher", new Vector2(0f, 1.1f), Vector2.One, RigidbodyType2D.Kinematic);
        scene.Start();
        for (var i = 0; i < 120; i++)
        {
            pusher.Transform.Position += new Vector3(0.03f, 0f, 0f);
            Simulate(scene, Step);
        }

        Assert.Equal(3.6f, pusher.Transform.Position.X, 0.01f);
        Assert.True(crate.Transform.Position.X >= 4.5f);
        Assert.Equal(Vector2.Zero, pusher.AttachedRigidbody!.Velocity);

        var before = crate.Transform.Position.X;
        pusher.AttachedRigidbody.Teleport(new Vector2(2f, 5f));
        Simulate(scene, 0.1f);
        Assert.Equal(5f, Y(pusher), 0.01f);
        Assert.Equal(before, crate.Transform.Position.X, 0.2f);
    }

    [Fact]
    public void Lift_MovedByItsTransform_CarriesWhoStandsOnIt()
    {
        var scene = NewScene();
        var lift = Box(scene, "Lift", Vector2.Zero, new Vector2(4f, 0.5f), RigidbodyType2D.Kinematic);
        var crate = Box(scene, "Crate", new Vector2(0f, 0.75f), Vector2.One, RigidbodyType2D.Dynamic);
        scene.Start();
        Simulate(scene, 0.2f);
        for (var i = 0; i < 100; i++)
        {
            lift.Transform.Position += new Vector3(0.02f, 0.02f, 0f);
            Simulate(scene, Step);
        }

        Simulate(scene, 0.5f);
        Assert.Equal(2f, crate.Transform.Position.X, 0.3f);
        Assert.Equal(2.75f, Y(crate), 0.05f);
    }

    [Fact]
    public void Door_PushesInsteadOfGoingThrough()
    {
        var scene = NewScene();
        Box(scene, "Floor", Vector2.Zero, new Vector2(40f, 1f));
        var door = Box(scene, "Door", new Vector2(0f, 1.6f), new Vector2(1f, 2f));
        var part = door.GameObject.AddComponent<Door2D>();
        (part.Slide, part.Seconds) = (new Vector2(3f, 0f), 1f);
        var crate = Box(scene, "Crate", new Vector2(1.5f, 1f), Vector2.One, RigidbodyType2D.Dynamic);
        scene.Start();
        Simulate(scene, 0.1f);
        part.Open();
        Simulate(scene, 1.5f);
        Assert.Equal(3f, door.Transform.Position.X, 0.01f);
        Assert.True(crate.Transform.Position.X >= 3.9f);
    }

    [Fact]
    public void ColliderSwitchedOffByAnEvent_IsToldNothingMore()
    {
        var scene = NewScene();
        Box(scene, "FloorA", new Vector2(-1f, 0f), new Vector2(2f, 1f));
        Box(scene, "FloorB", new Vector2(1f, 0f), new Vector2(2f, 1f));
        var crate = Box(scene, "Crate", new Vector2(0f, 1.2f), Vector2.One, RigidbodyType2D.Dynamic);
        var recorder = crate.GameObject.AddComponent<Recorder>();
        recorder.OnEnter = () => crate.Enabled = false;
        scene.Start();
        Simulate(scene, 1f);
        Assert.Single(recorder.Events, e => e.StartsWith("enter", StringComparison.Ordinal));
    }

    [Fact]
    public void Contacts_ListsWhatItTouches()
    {
        var scene = NewScene();
        var floor = Box(scene, "Floor", Vector2.Zero, new Vector2(20f, 1f));
        floor.Layer = 4;
        var crate = Box(scene, "Crate", new Vector2(0f, 1f), Vector2.One, RigidbodyType2D.Dynamic);
        scene.Start();
        Simulate(scene, 0.3f);
        var touched = new List<Collider2D>();
        crate.Contacts(touched);
        Assert.Same(floor, Assert.Single(touched));
        Assert.True(crate.AttachedRigidbody!.IsTouching(1u << 4));
        Assert.False(crate.AttachedRigidbody!.IsTouching(1u << 5));
    }
}
