// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Tests;

public sealed class ObjectGroupTests
{
    private readonly Scene _scene = new("Test");

    private GameObject Sprite(string name, float x, float y, Transform? parent = null, float size = 1f)
    {
        var gameObject = _scene.CreateGameObject(name, parent);
        gameObject.Transform.LocalPosition = new Vector3(x, y, 0f);
        gameObject.AddComponent<SpriteRenderer>().Size = new Vector2(size, size);
        return gameObject;
    }

    private static void Near(Vector2[] before, GameObject gameObject)
    {
        foreach (var (a, b) in before.Zip(Corners(gameObject)))
        {
            Assert.True(Vector2.Distance(a, b) < 1e-3f, $"{gameObject.Name}: {a} became {b}");
        }
    }

    private static Vector2[] Corners(GameObject gameObject) => SceneEditing.SpriteCorners(gameObject.GetComponent<SpriteRenderer>()!);

    [Fact]
    public void Group_StandsInTheMiddle_BelowTheSharedParent_AndMovesNothing()
    {
        var level = _scene.CreateGameObject("Level");
        (level.Transform.LocalPosition, level.Transform.LocalRotation2D, level.Transform.LocalScale) = (new Vector3(3, 1, 0), 30f, new Vector3(2f, 0.5f, 1f)); // slants what turns below it
        var (a, b) = (Sprite("A", 0, 0, level.Transform), Sprite("B", 4, 0, level.Transform));
        a.Transform.LocalRotation2D = 20f;
        var child = Sprite("Child", 1, 1, a.Transform);
        GameObject[] all = [a, b, child];
        var before = all.Select(Corners).ToArray();

        var group = ObjectGroups.Group(all, SceneEditing.Center([a, b]), "Door")!;

        Assert.Equal((true, "Door", level.Transform), (group.IsGroup, group.Name, group.Transform.Parent));
        Assert.Equal([a, b], group.Transform.Children.Select(c => c.GameObject));
        Assert.Equal(a, child.Transform.Parent!.GameObject);
        for (var i = 0; i < all.Length; i++)
        {
            Near(before[i], all[i]);
        }

        Assert.Equal("Door 1", ObjectGroups.Group([group], Vector3.Zero, "Door")!.Transform.Parent == level.Transform ? _scene.Find("Door 1")!.Name : "");
    }

    [Fact]
    public void ObjectsOfDifferentParents_MeetBelowTheNearestOneTheyShare()
    {
        var root = _scene.CreateGameObject("Root");
        var (left, right) = (_scene.CreateGameObject("Left", root.Transform), _scene.CreateGameObject("Right", root.Transform));
        left.Transform.LocalPosition = new Vector3(-5, 0, 0);
        var (a, b) = (Sprite("A", 0, 0, left.Transform), Sprite("B", 1, 0, right.Transform));
        var group = ObjectGroups.Group([a, b], SceneEditing.Center([a, b]))!;
        Assert.Equal(root.Transform, group.Transform.Parent);
        Assert.Equal(new Vector2(-5, 0), (Vector2)a.Transform.Position);
        Assert.Null(ObjectGroups.Group([], Vector3.Zero));
    }

    [Fact]
    public void Ungroup_KeepsPlaces_AlsoInATurnedAndMirroredGroup()
    {
        var (a, b) = (Sprite("A", 0, 0), Sprite("B", 4, 1));
        a.Transform.LocalRotation2D = 25f;
        var group = ObjectGroups.Group([a, b], SceneEditing.Center([a, b]))!;
        (group.Transform.LocalRotation2D, group.Transform.LocalScale) = (40f, new Vector3(-2, 2, 1));
        var before = new[] { a, b }.Select(Corners).ToArray();

        var (parts, bent) = ObjectGroups.Ungroup(group);

        Assert.Equal([a, b], parts);
        Assert.Empty(bent);
        Assert.True(group.IsDestroyed);
        Assert.Null(a.Transform.Parent);
        Near(before[0], a);
        Near(before[1], b);
    }

    [Fact]
    public void Ungroup_TellsOfASlant_AndKeepsAGroupThatDoesSomething()
    {
        var part = Sprite("A", 1, 0);
        part.Transform.LocalRotation2D = 45f;
        var group = ObjectGroups.Group([part], Vector3.Zero)!;
        group.AddComponent<Camera>();
        group.Transform.LocalScale = new Vector3(3, 1, 1);
        Assert.Equal([part], ObjectGroups.Ungroup(group).Bent);
        Assert.False(group.IsDestroyed);
        Assert.False(group.IsGroup);
    }

    [Fact]
    public void AClickTakesTheWholeGroup_ADoubleClickGoesIn_AndEscapeComesOut()
    {
        var (a, b, c) = (Sprite("A", 0, 0), Sprite("B", 2, 0), Sprite("C", 9, 0));
        var inner = ObjectGroups.Group([a, b], Vector3.Zero, "Inner")!;
        var d = Sprite("D", 4, 0);
        var outer = ObjectGroups.Group([inner, d], Vector3.Zero, "Outer")!;

        Assert.Equal(outer, ObjectGroups.Clicked(a, []));
        Assert.Equal(inner, ObjectGroups.Inside(a, [outer]));
        Assert.Equal(a, ObjectGroups.Inside(a, [inner]));
        Assert.Equal(a, ObjectGroups.Inside(a, [a]));
        Assert.Equal(b, ObjectGroups.Clicked(b, [a]));      // the inner one is open
        Assert.Equal(d, ObjectGroups.Clicked(d, [a]));      // and the outer one with it
        Assert.Equal(inner, ObjectGroups.Clicked(a, [d]));
        Assert.Equal(c, ObjectGroups.Clicked(c, [a]));
        Assert.Equal(outer, ObjectGroups.Clicked(a, [c]));  // selecting elsewhere closed them
        Assert.Equal((inner, outer, null), (ObjectGroups.Outside(a), ObjectGroups.Outside(inner), ObjectGroups.Outside(outer)));

        var level = _scene.CreateGameObject("Level");
        c.Transform.SetParent(level.Transform);
        Assert.Equal(c, ObjectGroups.Clicked(c, []));       // an ordinary parent is no group
    }

    [Fact]
    public void AGroupAndItsName_AreOneUndoStep()
    {
        var root = Directory.CreateTempSubdirectory("brls-group-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "Game", "startupScene": "Main.brls" }""");
            Directory.CreateDirectory(Path.Combine(root, "Assets"));
            File.WriteAllText(Path.Combine(root, "Assets", "Main.brls"), """{ "schemaVersion": 3, "name": "Main", "gameObjects": [] }""");
            var session = new EditorSession(GameProject.Load(root), Build.EngineModuleSet.CreateRegistry());
            var part = session.Scene.CreateGameObject("Part");
            session.Edited("Create");
            session.History.Commit();
            var group = ObjectGroups.Group([part], Vector3.Zero)!;
            session.Edited("Group");
            session.History.Commit();
            group.Name = "Door";
            session.Edited("Rename");
            session.History.CommitInto("Group");
            Assert.Equal(2, session.History.Count);

            session.History.Undo();
            Assert.Null(session.Scene.Find("Door"));
            Assert.Null(session.Scene.Find("Group"));
            Assert.Null(session.Scene.Find("Part")!.Transform.Parent);
            session.History.Redo();
            Assert.True(session.Scene.Find("Door")!.IsGroup);

            session.Scene.Find("Door")!.Name = "Gate";
            session.Edited("Rename");
            session.History.CommitInto("Something else");
            Assert.Equal(3, session.History.Count);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
