// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Tests;

/// <summary>The 2D scene's tools: drawing order, aligning, snapping to neighbours, resizing, collider shapes.</summary>
public sealed class SceneToolsTests
{
    private readonly Scene _scene = new("Test");

    private GameObject Sprite(string name, float x, float y, float width = 1f, float height = 1f, int order = 0, Transform? parent = null)
    {
        var gameObject = _scene.CreateGameObject(name, parent);
        gameObject.Transform.LocalPosition = new Vector3(x, y, 0f);
        var sprite = gameObject.AddComponent<SpriteRenderer>();
        (sprite.Size, sprite.SortingOrder) = (new Vector2(width, height), order);
        return gameObject;
    }

    private static int Order(GameObject gameObject) => gameObject.GetComponent<SpriteRenderer>()!.SortingOrder;

    private static void Near(Vector2 expected, Vector2 actual) => Assert.True(Vector2.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");

    [Fact]
    public void Forward_PassesTheNextThingItOverlaps_AndOnlyChangesTheChosen()
    {
        var (a, b, c, far) = (Sprite("A", 0, 0), Sprite("B", 0.5f, 0), Sprite("C", 0.2f, 0, order: 5), Sprite("Far", 50, 0, order: 3));
        Assert.True(DrawOrder.Move(_scene, [a], OrderStep.Forward));
        Assert.Equal(1, Order(a)); // equal numbers were in the way
        Assert.True(DrawOrder.Move(_scene, [a], OrderStep.Forward));
        Assert.Equal(6, Order(a)); // Far is not under it
        Assert.False(DrawOrder.Move(_scene, [a], OrderStep.Forward));
        Assert.True(DrawOrder.Move(_scene, [a], OrderStep.Backward));
        Assert.Equal(4, Order(a));
        Assert.True(DrawOrder.Move(_scene, [a], OrderStep.Back));
        Assert.Equal(-1, Order(a));
        Assert.False(DrawOrder.Move(_scene, [a], OrderStep.Back));
        Assert.Equal((0, 5, 3), (Order(b), Order(c), Order(far)));
    }

    [Fact]
    public void AGroup_MovesInTheOrderAsOne_AndSkipsAGapItDoesNotFit()
    {
        var parent = _scene.CreateGameObject("Door");
        var (frame, knob) = (Sprite("Frame", 0, 0, order: 0, parent: parent.Transform), Sprite("Knob", 0, 0, order: 1, parent: parent.Transform));
        Sprite("X", 0, 0, order: 2);
        Sprite("Y", 0, 0, order: 4);
        Assert.True(DrawOrder.Draws(parent));
        Assert.True(DrawOrder.Move(_scene, [parent, knob], OrderStep.Forward)); // the knob counts once
        Assert.Equal((5, 6), (Order(frame), Order(knob)));
        Assert.True(DrawOrder.Move(_scene, [parent], OrderStep.Backward));
        Assert.Equal((0, 1), (Order(frame), Order(knob)));
        Assert.False(DrawOrder.Draws(_scene.CreateGameObject("Empty")));
        Assert.False(DrawOrder.Move(_scene, [_scene.Find("Empty")!], OrderStep.Front));
    }

    [Fact]
    public void TheOrder_IsChangedWithinTheLayer_AndPickingGoesByWhatIsDrawn()
    {
        _scene.SortingLayers = new SortingLayers([new(0, "Default"), new(5, "Actors", SortByY: true)]);
        var (a, b, actor) = (Sprite("A", 0, 0), Sprite("B", 0, 0, order: 3), Sprite("Actor", 0, 0));
        actor.GetComponent<SpriteRenderer>()!.SortingLayer = 5;
        Assert.True(DrawOrder.Move(_scene, [a], OrderStep.Front));
        Assert.Equal((4, 0), (Order(a), Order(actor)));
        Assert.False(DrawOrder.Move(_scene, [actor], OrderStep.Back)); // alone on its layer

        var hero = _scene.CreateGameObject("Hero");
        hero.Transform.Position = new Vector2(0f, 0.2f);
        var group = hero.AddComponent<SortingGroup2D>();
        group.SortingLayer = 5;
        var (body, hat) = (Sprite("Body", 0, 0, order: 1, parent: hero.Transform), Sprite("Hat", 0, 0, order: 2, parent: hero.Transform));
        Assert.Equal([actor, hat, body, a, b], SceneEditing.PickAll(_scene, Vector2.Zero, 0f)); // the actor stands lower
        Assert.True(DrawOrder.Move(_scene, [hero], OrderStep.Front));
        Assert.Equal((1, 1, 2), (group.SortingOrder, Order(body), Order(hat)));
        Assert.True(DrawOrder.Move(_scene, [body], OrderStep.Front)); // inside the group
        Assert.Equal((1, 3), (group.SortingOrder, Order(body)));
        Assert.Equal([body, hat, actor, a, b], SceneEditing.PickAll(_scene, Vector2.Zero, 0f));
    }

    [Fact]
    public void Align_AndDistribute_GoByTheOutlines()
    {
        var (a, b, c) = (Sprite("A", 0, 0, 2, 2), Sprite("B", 3, 5, 1, 1), Sprite("C", 11, 2, 2, 4));
        Assert.True(Arrange.Align([a, b, c], AlignTo.Left));
        Assert.Equal((0f, -0.5f, 0f), (a.Transform.Position.X, b.Transform.Position.X, c.Transform.Position.X));
        Assert.False(Arrange.Align([a, b, c], AlignTo.Left));
        Assert.True(Arrange.Align([a, b, c], AlignTo.Top));
        Assert.Equal((4.5f, 5f, 3.5f), (a.Transform.Position.Y, b.Transform.Position.Y, c.Transform.Position.Y));

        (a.Transform.Position, b.Transform.Position, c.Transform.Position) = (new Vector2(0, 0), new Vector2(3, 0), new Vector2(11, 0));
        Assert.True(Arrange.Distribute([c, a, b], vertically: false));
        Near(new Vector2(5.5f, 0), (Vector2)b.Transform.Position); // gaps of four between edges
        Assert.Equal((0f, 11f), (a.Transform.Position.X, c.Transform.Position.X));
        Assert.False(Arrange.Distribute([a, b], vertically: true));
    }

    [Fact]
    public void ADraggedBox_IsHeldToItsNeighbours_WithinReach()
    {
        var moving = Sprite("Moving", 0, 0);
        Sprite("Its child", 0.02f, 0, parent: moving.Transform);
        Sprite("Next", 3, 0.05f);
        var hidden = Sprite("Hidden", 0, 1.03f);
        var snap = new NeighbourSnap();
        snap.Begin(NeighbourSnap.Around(_scene, [moving], new Rect(-10, -10, 20, 20), o => o != hidden));

        var by = snap.Move(new Rect(1.45f, -0.5f, 1f, 1f), 0.1f);
        Near(new Vector2(0.05f, 0.05f), by); // its right edge to the left one of Next, and level with it
        Assert.Contains(snap.Guides, g => g.From.X == 2.5f && g.To.X == 2.5f);
        Assert.Equal(4, snap.Guides.Count);
        Near(new Vector2(0f, 0.05f), snap.Move(new Rect(1.45f, -0.5f, 1f, 1f), 0.1f, x: false));
        Near(Vector2.Zero, snap.Move(new Rect(1.2f, 5f, 1f, 1f), 0.1f));
        Assert.Empty(snap.Guides);
        Assert.Equal(2.5f, snap.Edge(2.44f, 0.1f, vertical: true));
        Assert.Equal(2.3f, snap.Edge(2.3f, 0.1f, vertical: true));
    }

    [Theory]
    [InlineData(1, 1, false, false, 0f, 0f, 4f, 3f)]
    [InlineData(-1, 1, false, false, 1.5f, 0f, 0.5f, 3f)]
    [InlineData(1, 0, false, false, 0f, 0f, 4f, 1f)]
    [InlineData(1, 1, true, false, 0f, 0f, 6f, 3f)]
    [InlineData(1, 1, false, true, -2f, -2f, 6f, 5f)]
    [InlineData(1, 0, true, false, 0f, -0.5f, 4f, 2f)]
    [InlineData(-1, -1, false, false, 1.99f, 0.99f, 0.01f, 0.01f)]
    public void AHandle_ResizesTheBox(int x, int y, bool proportional, bool center, float left, float bottom, float width, float height)
    {
        var to = (x, y) switch { (-1, 1) => new Vector2(1.5f, 3f), _ => new Vector2(4f, 3f) };
        var now = RectTool.Resize(new Rect(0, 0, 2, 1), new BoxHandle(x, y), to, proportional, center);
        Near(new Vector2(left, bottom), now.Position);
        Near(new Vector2(width, height), now.Size);
    }

    [Fact]
    public void Handles_AreHitInATurnedBox()
    {
        var space = Matrix4x4.TRS(new Vector3(10, 0, 0), Quaternion.Euler(0, 0, 90f), new Vector3(1, -1, 1));
        var box = new Rect(-1, -1, 2, 2);
        Assert.Equal(new BoxHandle(1, 0), RectTool.Hit(box, space, new Vector2(10.3f, 1f), 0.01f));
        Assert.Equal(new BoxHandle(1, 1), RectTool.Hit(box, space, new Vector2(11f, 1f), 0.01f));
        Assert.Equal(BoxHandle.Body, RectTool.Hit(box, space, new Vector2(10.1f, 0.1f), 0.01f));
        Assert.Null(RectTool.Hit(box, space, new Vector2(12f, 0f), 0.01f));
    }

    [Fact]
    public void ASprite_ChangesItsSize_WhileTheOtherCornerStays_WhateverItsPivotTurnAndParent()
    {
        var parent = _scene.CreateGameObject("Parent");
        (parent.Transform.LocalPosition, parent.Transform.LocalRotation2D, parent.Transform.LocalScale) = (new Vector3(4, 2, 0), 30f, new Vector3(-2, 2, 1));
        var gameObject = Sprite("Wall", 1, 1, 2, 1, parent: parent.Transform);
        var sprite = gameObject.GetComponent<SpriteRenderer>()!;
        sprite.Pivot = new Vector2(0f, 0.25f);
        gameObject.Transform.LocalRotation2D = 15f;
        var box = gameObject.AddComponent<BoxCollider2D>();
        (box.Size, box.Offset) = (new Vector2(2, 1), new Vector2(1f, 0.25f)); // just over the picture
        var before = SceneEditing.SpriteCorners(sprite);

        var resize = new BoxResize();
        Assert.True(resize.Begin([gameObject]));
        resize.Apply(RectTool.Resize(resize.Box, new BoxHandle(1, 1), RectTool.At(resize.Box, new BoxHandle(1, 1)) + new Vector2(2, 1)));
        resize.Apply(RectTool.Resize(resize.Box, new BoxHandle(1, 1), RectTool.At(resize.Box, new BoxHandle(1, 1)) + new Vector2(2, 1))); // nothing adds up

        Near(new Vector2(4, 2), sprite.Size);
        Assert.Equal(Vector3.One, gameObject.Transform.LocalScale);
        var after = SceneEditing.SpriteCorners(sprite);
        Near(before[0], after[0]);
        Near(after[0] + ((before[2] - before[0]) * 2f), after[2]);
        Near(new Vector2(4, 2), box.Size);
        Near(new Vector2(2, 0.5f), box.Offset);
    }

    [Fact]
    public void WhatHasNoSize_ChangesItsScale_AndSeveralShareABox()
    {
        var group = _scene.CreateGameObject("Group");
        var (a, b) = (Sprite("A", -1, 0, parent: group.Transform), Sprite("B", 1, 0, parent: group.Transform));
        var resize = new BoxResize();
        Assert.True(resize.Begin([group]));
        Assert.Equal(new Rect(-1.5f, -0.5f, 3f, 1f), resize.Box);
        resize.Apply(new Rect(-1.5f, -0.5f, 6f, 1f));
        Assert.Equal(new Vector3(2, 1, 1), group.Transform.LocalScale);
        Near(new Vector2(-0.5f, 0), (Vector2)a.Transform.Position);
        Near(new Vector2(3.5f, 0), (Vector2)b.Transform.Position);
        Assert.Equal(Vector2.One, a.GetComponent<SpriteRenderer>()!.Size);

        var (c, d) = (Sprite("C", 0, 10), Sprite("D", 4, 10));
        d.Transform.LocalRotation2D = 90f;
        Assert.True(resize.Begin([c, d]));
        resize.Apply(new Rect(-0.5f, 9.5f, 10f, 1f)); // twice as wide
        Near(new Vector2(2, 1), c.GetComponent<SpriteRenderer>()!.Size);
        Near(new Vector2(1, 2), d.GetComponent<SpriteRenderer>()!.Size); // its own up is the world's across
        Near(new Vector2(8.5f, 10), (Vector2)d.Transform.Position);

        Assert.False(resize.Begin([_scene.CreateGameObject("Nothing to see")]));
        var wall = _scene.CreateGameObject("Unseen wall");
        wall.AddComponent<BoxCollider2D>();
        Assert.True(resize.Begin([wall]));
        resize.Apply(new Rect(-0.5f, -0.5f, 3f, 1f));
        Assert.Equal((new Vector2(3, 1), Vector3.One), (wall.GetComponent<BoxCollider2D>()!.Size, wall.Transform.LocalScale));
        Near(new Vector2(1, 0), (Vector2)wall.Transform.Position);
    }

    [Fact]
    public void ColliderShapes_LieWhereThePhysicsHasThem()
    {
        var gameObject = _scene.CreateGameObject("Ball");
        (gameObject.Transform.Position, gameObject.Transform.LocalScale) = (new Vector3(1, 1, 0), new Vector3(-2, 4, 1));
        var circle = gameObject.AddComponent<CircleCollider2D>();
        circle.Offset = new Vector2(1, 0);
        var (box, space) = ColliderShapes.BoxOf(circle)!.Value;
        Near(new Vector2(-1, 1), (Vector2)space.MultiplyPoint3x4(box.Center)); // mirrored, as in the physics
        Near(new Vector2(-3, 1), (Vector2)space.MultiplyPoint3x4(RectTool.At(box, new BoxHandle(1, 0)))); // the larger side's scale
        ColliderShapes.Set(circle, new Rect(box.Position, box.Size));
        Assert.Equal((0.5f, new Vector2(1, 0)), (circle.Radius, circle.Offset));

        var rectangle = gameObject.AddComponent<BoxCollider2D>();
        ColliderShapes.Set(rectangle, new Rect(0, 0, 2, 1));
        Assert.Equal((new Vector2(2, 1), new Vector2(1, 0.5f)), (rectangle.Size, rectangle.Offset));
        Assert.Equal([circle, rectangle], ColliderShapes.Of(gameObject));
        gameObject.Transform.LocalScale = new Vector3(0, 1, 1);
        Assert.Null(ColliderShapes.BoxOf(rectangle));
    }

    [Fact]
    public void PolygonPoints_AreFoundMovedAddedAndRemoved_AlsoOnAMirroredObject()
    {
        var gameObject = _scene.CreateGameObject("Rock");
        (gameObject.Transform.Position, gameObject.Transform.LocalScale) = (new Vector3(10, 0, 0), new Vector3(-2, 2, 1));
        var polygon = gameObject.AddComponent<PolygonCollider2D>();
        var before = polygon.Points = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
        polygon.Offset = new Vector2(1, 0);
        Near(new Vector2(6, 0), PolygonPoints.InWorld(polygon)[1]);
        Assert.Equal((1, false), PolygonPoints.Hit(polygon, new Vector2(6.05f, 0), 0.01f));
        Assert.Equal((0, true), PolygonPoints.Hit(polygon, new Vector2(7, 0.05f), 0.01f));
        Assert.Null(PolygonPoints.Hit(polygon, new Vector2(7, 1), 0.01f));

        Assert.Equal(1, PolygonPoints.Add(polygon, 0, new Vector2(7, 0)));
        Near(new Vector2(0.5f, 0), polygon.Points[1]);
        PolygonPoints.Move(polygon, 1, new Vector2(7, -2));
        Near(new Vector2(7, -2), PolygonPoints.InWorld(polygon)[1]);
        Assert.Equal(new Vector2(1, 0), before[1]); // the list of before is what undo keeps
        Assert.True(PolygonPoints.Remove(polygon, 1));
        Assert.Equal(before, polygon.Points);
        Assert.True(PolygonPoints.Remove(polygon, 0));
        Assert.False(PolygonPoints.Remove(polygon, 0)); // a triangle stays one
        Assert.True(ColliderShapes.Has(gameObject));
    }

    [Fact]
    public void APicture_GivesTheLineAroundItsLargestPart()
    {
        const int Side = 100;
        var pixels = new byte[Side * Side * 4];
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                var away = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(50, 30)); // a ring, high up in the picture
                pixels[(((y * Side) + x) * 4) + 3] = (byte)(away is < 25 and > 10 || (x < 5 && y > 95) ? 255 : 20);
            }
        }

        var outline = PictureOutline.Of(Side, Side, pixels);
        Assert.InRange(outline.Count, 8, 24);
        Assert.True(PolygonShapes2D.IsSimple(outline));
        Assert.All(outline, p => Assert.InRange(Vector2.Distance(p, new Vector2(0.5f, 0.7f)), 0.23f, 0.27f));
        Assert.Empty(PictureOutline.Of(2, 2, new byte[16]));
        Assert.Equal(4, PictureOutline.Of(1, 1, [0, 0, 0, 255]).Count);

        var gameObject = Sprite("Wheel", 0, 0, 2, 4);
        var sprite = gameObject.GetComponent<SpriteRenderer>()!;
        var polygon = gameObject.AddComponent<PolygonCollider2D>();
        (sprite.FlipX, polygon.Offset) = (true, Vector2.One);
        PolygonPoints.Take(polygon, sprite, [new(0, 0), new(0.25f, 0), new(0, 1)]);
        Assert.Equal((Vector2.Zero, new Vector2(1, -2), new Vector2(0.5f, -2), new Vector2(1, 2)), (polygon.Offset, polygon.Points[0], polygon.Points[1], polygon.Points[2]));
    }

    [Fact]
    public void APlatform_HoldsFromTheTopOfWhateverItsShapeIs()
    {
        var gameObject = _scene.CreateGameObject("Plank");
        gameObject.Transform.Position = new Vector3(2, 0, 0);
        gameObject.Transform.Rotation2D = 90f;
        var box = gameObject.AddComponent<BoxCollider2D>();
        box.Size = new Vector2(4, 1);
        var (at, up) = ColliderShapes.Side(box)!.Value;
        Near(new Vector2(1.5f, 0), at);
        Near(new Vector2(-1, 0), up);
        gameObject.Transform.LocalScale = new Vector3(1, -1, 1);
        Near(new Vector2(1, 0), ColliderShapes.Side(box)!.Value.Up);
        Assert.Null(ColliderShapes.Side(_scene.CreateGameObject("Map").AddComponent<TilemapCollider2D>()));
    }

    [Fact]
    public void WhatLiesUnderTheMouse_IsListedFromTheTop()
    {
        var (low, high, near) = (Sprite("Low", 0, 0, 4, 4), Sprite("High", 0.3f, 0, 2, 2, order: 2), Sprite("Low too", 0, 0, 3, 3));
        var ground = _scene.CreateGameObject("Ground");
        ground.Transform.Position = new Vector3(-5, -5, 0);
        ground.AddComponent<Tilemap>().SetTile(5, 5, 0);
        Assert.Equal([high, ground, near, low], SceneEditing.PickAll(_scene, new Vector2(0.4f, 0.4f), 0.1f));
        Assert.Equal(high, SceneEditing.Pick(_scene, new Vector2(0.4f, 0.4f), 0.1f));
        Assert.Equal(new Rect(0, 0, 1, 1), SceneEditing.OwnBounds(ground));
        Assert.Null(SceneEditing.TreeBounds(_scene.CreateGameObject("Empty")));
    }
}
