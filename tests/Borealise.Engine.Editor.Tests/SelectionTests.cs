// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Tests;

public sealed class SelectionTests
{
    private readonly Scene _scene = new("Test");

    private GameObject Sprite(string name, float x, float y, float size = 1f, Transform? parent = null)
    {
        var gameObject = _scene.CreateGameObject(name, parent);
        gameObject.Transform.Position = new Vector3(x, y, 0f);
        gameObject.AddComponent<SpriteRenderer>().Size = new Vector2(size, size);
        return gameObject;
    }

    [Fact]
    public void ObjectsAreAddedAndTakenOut_AndTheLastOneIsShown()
    {
        var (a, b, c) = (Sprite("A", 0, 0), Sprite("B", 2, 0), Sprite("C", 4, 0));
        var selection = new Selection();
        selection.Select([a, b]);
        selection.Toggle(c);
        Assert.Equal((c.Id, 3), (selection.Id, selection.Ids.Count));
        selection.Toggle(c);
        Assert.Equal(b, selection.Resolve(_scene));
        b.Destroy();
        selection.Prune(_scene);
        Assert.Equal([a], selection.ResolveAll(_scene));
        selection.SelectAsset(Guid.NewGuid());
        Assert.Null(selection.Id);
    }

    [Fact]
    public void AFrame_CatchesWhatItTouches_ButNotTheSkyBehindIt()
    {
        var (sky, near, far) = (Sprite("Sky", 0, 0, 100f), Sprite("Near", 1, 1), Sprite("Far", 9, 9));
        _scene.CreateGameObject("Empty");
        Assert.Equal([near], SceneEditing.InFrame(_scene, new Vector2(3, 3), new Vector2(-1, -1)));
        Assert.Equal([sky, near, far], SceneEditing.InFrame(_scene, new Vector2(-60, -60), new Vector2(60, 60)));
        Assert.Equal([far], SceneEditing.InFrame(_scene, new Vector2(8, 8), new Vector2(70, 70))); // over the sky's edge
        Assert.Empty(SceneEditing.InFrame(_scene, new Vector2(3, 3), new Vector2(-1, -1), _ => false));
    }

    [Fact]
    public void AGroup_MovesAndTurnsWithTheDraggedOne_AndChildrenOnlyOnce()
    {
        var (a, b) = (Sprite("A", 0, 0), Sprite("B", 2, 0));
        var child = Sprite("Child", 3, 0, parent: b.Transform);
        var top = GroupDrag.TopLevel([a, child, b]);
        Assert.Equal([a, b], top);

        var group = new GroupDrag();
        group.Begin(a.Transform, top);
        a.Transform.Position = new Vector3(0, 5, 0);
        group.Follow(a.Transform);
        group.Follow(a.Transform); // nothing adds up
        Assert.Equal(new Vector3(2, 5, 0), b.Transform.Position);
        Assert.Equal(new Vector3(3, 5, 0), child.Transform.Position);

        group.Begin(a.Transform, top);
        a.Transform.Rotation2D = 90f;
        a.Transform.LocalScale = new Vector3(2, 1, 1);
        group.Follow(a.Transform);
        Assert.True((b.Transform.Position - new Vector3(0, 7, 0)).Magnitude < 1e-3f, b.Transform.Position.ToString());
        Assert.Equal(90f, b.Transform.Rotation2D, 2);
        Assert.Equal(2f, b.Transform.LocalScale.X, 3);
    }

    [Fact]
    public void WithSnapping_AnObjectLandsOnTheGrid()
    {
        var a = Sprite("A", 0.3f, 0.2f);
        var gizmo = new TransformGizmo();
        gizmo.BeginDrag(a.Transform, GizmoHandle.Free, Vector2.Zero, 0.01f);
        gizmo.Drag(a.Transform, new Vector2(1.1f, 0.9f), snap: true);
        Assert.Equal(new Vector3(1.5f, 1f, 0f), a.Transform.Position);
        gizmo.Drag(a.Transform, new Vector2(1.1f, 0.9f));
        Assert.Equal(1.4f, a.Transform.Position.X, 4);
        gizmo.EndDrag();

        gizmo.BeginDrag(a.Transform, GizmoHandle.AxisX, Vector2.Zero, 0.01f);
        var height = a.Transform.Position.Y;
        gizmo.Drag(a.Transform, new Vector2(1f, 7f), snap: true);
        Assert.Equal(new Vector3(2.5f, height, 0f), a.Transform.Position);
    }
}
