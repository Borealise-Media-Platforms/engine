// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.
using Borealise.Engine.Mathematics;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.Scenes;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.PhysicsTests;

public class PartsAndSmoothMotionTests
{
    private const float Step = 1f / 60f;

    private sealed class Recorder : Component, ICollisionHandler2D, ITriggerHandler2D
    {
        public List<string> Events { get; } = [];

        public void OnCollisionEnter2D(Collision2D collision) => Events.Add($"enter {collision.Collider.GameObject.Name}-{collision.GameObject.Name}");

        public void OnCollisionExit2D(Collision2D collision) => Events.Add($"exit {collision.Collider.GameObject.Name}-{collision.GameObject.Name}");
    }

    private static Scene NewScene() => new() { RethrowScriptExceptions = true };

    private static BoxCollider2D Box(Scene scene, string name, Vector2 position, Vector2 size, RigidbodyType2D? body = null, GameObject? parent = null)
    {
        var go = scene.CreateGameObject(name);
        if (parent is not null)
        {
            go.Transform.SetParent(parent.Transform);
        }

        go.Transform.Position = position;
        var collider = go.AddComponent<BoxCollider2D>();
        collider.Size = size;
        if (body is { } type)
        {
            go.AddComponent<Rigidbody2D>().BodyType = type;
        }

        return collider;
    }

    private static void Simulate(Scene scene, float seconds)
    {
        for (var t = 0f; t < seconds - 1e-4f; t += Step)
        {
            scene.FixedUpdate(Step);
        }
    }

    [Fact]
    public void Child_IsPartOfTheBody_AndBothObjectsHearOfIt()
    {
        var scene = NewScene();
        var floor = Box(scene, "Floor", Vector2.Zero, new Vector2(20f, 1f));
        var body = Box(scene, "Body", new Vector2(0f, 3f), Vector2.One, RigidbodyType2D.Dynamic);
        var foot = Box(scene, "Foot", new Vector2(0f, 2f), Vector2.One, parent: body.GameObject);
        var (atBody, atFoot) = (body.GameObject.AddComponent<Recorder>(), foot.GameObject.AddComponent<Recorder>());
        scene.Start();
        Assert.Equal(2f, body.AttachedRigidbody!.Mass, 0.01f);
        Assert.Same(body.AttachedRigidbody, foot.AttachedRigidbody);
        Simulate(scene, 1.5f);
        Assert.Equal(2f, body.Transform.Position.Y, 0.05f); // on its foot
        Assert.Equal(1f, foot.Transform.Position.Y, 0.05f);
        Assert.Equal(["enter Foot-Floor"], atBody.Events);
        Assert.Equal(["enter Foot-Floor"], atFoot.Events);
        var touched = new List<Collider2D>();
        foot.Contacts(touched);
        Assert.Same(floor, Assert.Single(touched));

        foot.Enabled = false;
        Simulate(scene, 1f);
        Assert.Equal(1f, body.Transform.Position.Y, 0.05f);
        Assert.Contains("exit Foot-Floor", atBody.Events);
        scene.Destroy(foot.GameObject);
        Simulate(scene, 0.1f);
        Assert.Equal(1f, body.AttachedRigidbody!.Mass, 0.01f);
    }

    [Fact]
    public void Child_WithoutTheSwitch_StandsByItself_AndJoinsWhenItIsTurnedOn()
    {
        var scene = NewScene();
        var body = Box(scene, "Body", Vector2.Zero, Vector2.One, RigidbodyType2D.Dynamic);
        body.GameObject.GetComponent<Rigidbody2D>()!.ChildColliders = false;
        var child = Box(scene, "Child", new Vector2(2f, 0f), Vector2.One, parent: body.GameObject);
        scene.Start();
        Simulate(scene, Step);
        Assert.Null(child.AttachedRigidbody);
        Assert.Equal(2, PhysicsWorld2D.For(scene).BodyCount);
        body.AttachedRigidbody!.ChildColliders = true;
        Simulate(scene, Step);
        Assert.Same(body.AttachedRigidbody, child.AttachedRigidbody);
        Assert.Equal(1, PhysicsWorld2D.For(scene).BodyCount);
        body.AttachedRigidbody.ChildColliders = false;
        Simulate(scene, Step);
        Assert.Equal(2, PhysicsWorld2D.For(scene).BodyCount);
    }

    [Fact]
    public void Child_OfATurnedAndMirroredBody_LiesWhereItIsSeen()
    {
        var scene = NewScene();
        var body = Box(scene, "Body", new Vector2(5f, 5f), Vector2.One, RigidbodyType2D.Kinematic);
        body.Transform.Rotation2D = 90f;
        body.Transform.LocalScale = new Vector3(-1f, 1f, 1f);
        var hand = scene.CreateGameObject("Hand");
        hand.Transform.SetParent(body.Transform, worldPositionStays: false);
        hand.Transform.LocalPosition = new Vector3(2f, 0f, 0f);
        var sword = hand.AddComponent<BoxCollider2D>();
        (sword.Size, sword.Offset) = (new Vector2(1f, 0.2f), new Vector2(0.5f, 0f));
        scene.Start();
        var at = (Vector2)hand.Transform.TransformPoint(new Vector3(0.9f, 0f, 0f));
        var found = new List<Collider2D>();
        PhysicsWorld2D.For(scene).OverlapCircle(at, 0.01f, found);
        Assert.Same(sword, Assert.Single(found));
        Assert.Equal(1, PhysicsWorld2D.For(scene).BodyCount);
    }

    [Fact]
    public void Child_ThatMovesOnItsBody_TakesItsShapeAlong_AndTheBodyKeepsItsForce()
    {
        var scene = NewScene();
        PhysicsWorld2D.For(scene).Gravity = Vector2.Zero;
        var body = Box(scene, "Body", Vector2.Zero, Vector2.One, RigidbodyType2D.Dynamic);
        var arm = Box(scene, "Arm", new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), parent: body.GameObject);
        arm.Density = 0f;
        scene.Start();
        Simulate(scene, Step);
        body.AttachedRigidbody!.AddForce(new Vector2(60f, 0f));
        arm.Transform.LocalPosition = new Vector3(0f, 3f, 0f);
        Simulate(scene, Step);
        Assert.Equal(1f, body.AttachedRigidbody.Velocity.X, 0.05f);
        var found = new List<Collider2D>();
        PhysicsWorld2D.For(scene).OverlapCircle((Vector2)arm.Transform.Position, 0.05f, found);
        Assert.Same(arm, Assert.Single(found));
        PhysicsWorld2D.For(scene).OverlapCircle(new Vector2(1f, 0f), 0.05f, found);
        Assert.Empty(found);
    }

    [Fact]
    public void Child_GivenToAnotherObject_LeavesTheBody()
    {
        var scene = NewScene();
        var body = Box(scene, "Body", Vector2.Zero, Vector2.One, RigidbodyType2D.Kinematic);
        var part = Box(scene, "Part", new Vector2(2f, 0f), Vector2.One, parent: body.GameObject);
        scene.Start();
        Simulate(scene, Step);
        part.Transform.SetParent(null);
        Simulate(scene, Step * 2f);
        Assert.Equal(2, PhysicsWorld2D.For(scene).BodyCount);
        part.Transform.SetParent(body.Transform);
        Simulate(scene, Step * 2f);
        Assert.Equal(1, PhysicsWorld2D.For(scene).BodyCount);
    }

    [Fact]
    public void Polygon_BentInwards_IsHollowThere()
    {
        var scene = NewScene();
        var ell = scene.CreateGameObject("L").AddComponent<PolygonCollider2D>();
        ell.Points = [new(0f, 0f), new(0f, 3f), new(1f, 3f), new(1f, 1f), new(3f, 1f), new(3f, 0f)]; // clockwise
        scene.Start();
        var found = new List<Collider2D>();
        var world = PhysicsWorld2D.For(scene);
        foreach (var (point, solid) in new[] { (new Vector2(0.5f, 2.5f), true), (new Vector2(2.5f, 0.5f), true), (new Vector2(0.5f, 0.5f), true), (new Vector2(2f, 2f), false) })
        {
            world.OverlapCircle(point, 0f, found);
            Assert.Equal(solid, found.Count == 1);
        }

        Assert.Equal(2, PolygonShapes2D.Parts(ell.Points).Count); // not one for each three corners
    }

    [Fact]
    public void Polygon_WhoseEdgesCross_TakesTheLineAroundIt()
    {
        Vector2[] bow = [new(0f, 0f), new(2f, 2f), new(2f, 0f), new(0f, 2f)];
        Assert.False(PolygonShapes2D.IsSimple(bow));
        Assert.Equal([0, 2], PolygonShapes2D.Crossings(bow));
        Assert.Equal(4, PolygonShapes2D.Solid(bow).Count);
        Assert.Single(PolygonShapes2D.Parts(bow));
        Assert.Empty(PolygonShapes2D.Parts([]));
        Assert.Empty(PolygonShapes2D.Parts([new(0f, 0f), new(1f, 1f), new(2f, 2f)]));
    }

    [Fact]
    public void SmoothMotion_ShowsEvenWays_AndTheBodyStaysWhereItIs()
    {
        var scene = NewScene();
        PhysicsWorld2D.For(scene).Gravity = Vector2.Zero;
        var body = Box(scene, "Ball", Vector2.Zero, Vector2.One, RigidbodyType2D.Dynamic).AttachedRigidbody!;
        var child = scene.CreateGameObject("Hat");
        child.Transform.SetParent(body.Transform);
        body.Velocity = new Vector2(6f, 0f); // 0.1 a step
        scene.Start();
        var fixedStep = new FixedTimestep(Step);
        var shown = new List<float>();
        for (var frame = 0; frame < 60; frame++)
        {
            for (var steps = fixedStep.Accumulate(1f / 144f); steps > 0; steps--)
            {
                scene.FixedUpdate(Step);
                Assert.Equal(body.Position.X, body.Transform.Position.X, 1e-5f);
            }

            var before = body.Position.X;
            scene.Update(new FrameTime(1f / 144f, 1f / 144f, 0d, 0d, frame) { BehindStep = 1f - fixedStep.Alpha });
            Assert.Equal(before, body.Position.X);
            Assert.Equal(body.Transform.Position.X, child.Transform.Position.X, 1e-5f);
            shown.Add(body.Transform.Position.X);
        }

        var ways = shown.Zip(shown.Skip(1), (a, b) => b - a).Skip(5).ToList();
        Assert.All(ways, w => Assert.Equal(6f / 144f, w, 0.002f));
    }

    [Fact]
    public void SmoothMotion_HasNoTrailAfterATeleport_AndTakesAMoveFromUpdate()
    {
        var scene = NewScene();
        PhysicsWorld2D.For(scene).Gravity = Vector2.Zero;
        var body = Box(scene, "Ball", Vector2.Zero, Vector2.One, RigidbodyType2D.Kinematic).AttachedRigidbody!;
        body.Velocity = new Vector2(6f, 0f);
        scene.Start();
        var half = new FrameTime(Step, Step, 0d, 0d, 1) { BehindStep = 0.5f };
        Simulate(scene, Step * 3f);
        scene.Update(half);
        Assert.Equal(0.25f, body.Transform.Position.X, 0.001f);
        body.Teleport(new Vector2(50f, 0f));
        Assert.Equal(50f, body.Position.X);
        scene.Update(half);
        Assert.Equal(50f, body.Transform.Position.X);
        Simulate(scene, Step);
        scene.Update(half);
        Assert.InRange(body.Transform.Position.X, 50f, 50.2f);

        // Moved a little every frame, as a script does it in Update: nothing of the way is lost.
        body.Velocity = Vector2.Zero;
        Simulate(scene, Step * 2f);
        scene.Update(half);
        var from = body.Transform.Position.X;
        for (var i = 0; i < 30; i++)
        {
            scene.Update(half);
            body.Transform.Position += new Vector3(0.1f, 0f, 0f);
            Simulate(scene, Step);
        }

        Assert.Equal(from + 3f, body.Position.X, 0.01f);
    }

    [Fact]
    public void ANewSize_WhileItIsShownBehind_DoesNotMoveTheBody()
    {
        var scene = NewScene();
        PhysicsWorld2D.For(scene).Gravity = Vector2.Zero;
        var box = Box(scene, "Ball", Vector2.Zero, Vector2.One, RigidbodyType2D.Dynamic);
        box.AttachedRigidbody!.Velocity = new Vector2(6f, 0f);
        scene.Start();
        Simulate(scene, Step * 5f);
        scene.Update(new FrameTime(Step, Step, 0d, 0d, 1) { BehindStep = 1f });
        box.Size = new Vector2(2f, 1f);
        PhysicsWorld2D.For(scene).Flush();
        Assert.Equal(0.5f, box.AttachedRigidbody.Position.X, 0.001f);
        Simulate(scene, Step);
        Assert.Equal(0.6f, box.AttachedRigidbody.Position.X, 0.001f);
    }

    [Fact]
    public void OldScenes_DoWhatTheyDid_AndNewSettingsAreSaved()
    {
        var registry = Physics2DComponents.Register(ComponentRegistry.CreateDefault());
        var serializer = new SceneSerializer(registry);
        var scene = NewScene();
        var body = scene.CreateGameObject("Body").AddComponent<Rigidbody2D>();
        var polygon = body.GameObject.AddComponent<PolygonCollider2D>();
        (polygon.Points, polygon.Layer, polygon.OneWay) = ([new(0f, 0f), new(1f, 0f), new(0f, 1f)], 7, true);
        body.GameObject.AddComponent<CapsuleCollider2D>().Size = new Vector2(1f, 3f);
        Assert.True(body is { SmoothMotion: true, ChildColliders: true });

        var json = JObject.Parse(serializer.Serialize(scene));
        var again = serializer.Deserialize(json.ToString()).Scene.Find("Body")!;
        Assert.True(again.GetComponent<Rigidbody2D>() is { SmoothMotion: true, ChildColliders: true });
        Assert.True(again.GetComponent<PolygonCollider2D>() is { Layer: 7, OneWay: true, Points.Length: 3 });
        Assert.Equal(new Vector2(1f, 3f), again.GetComponent<CapsuleCollider2D>()!.Size);

        foreach (var token in json.Descendants().OfType<JProperty>().Where(p => p.Name is "smoothMotion" or "childColliders").ToList())
        {
            token.Remove();
        }

        var old = serializer.Deserialize(json.ToString()).Scene.Find("Body")!;
        Assert.True(old.GetComponent<Rigidbody2D>() is { SmoothMotion: false, ChildColliders: false });
    }
}
