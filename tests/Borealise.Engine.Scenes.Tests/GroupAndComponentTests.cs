// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Scenes.Tests;

public sealed class Bag : Component
{
    public List<string> Things = ["map"];
    public Camera? Eye;

    [HideInInspector]
    public int Secret = 1;
}

public sealed class GroupAndComponentTests
{
    private readonly SceneSerializer _serializer = new(TestRegistry.Create().Register<Bag>().Register<PlainMover>());

    [Fact]
    public void AGroup_IsSavedAsOne_AndNothingIsWrittenForOthers()
    {
        var scene = new Scene();
        scene.CreateGameObject("Door").IsGroup = true;
        scene.CreateGameObject("Level");
        var json = _serializer.Serialize(scene);
        Assert.Single(JObject.Parse(json).Descendants().OfType<JProperty>(), p => p.Name == "group");
        var loaded = _serializer.Deserialize(json);
        Assert.Empty(loaded.Diagnostics);
        Assert.True(loaded.Scene.Find("Door")!.IsGroup);
        Assert.False(loaded.Scene.Find("Level")!.IsGroup);
        Assert.True(_serializer.InstantiatePrefab(_serializer.SerializePrefab(loaded.Scene.Find("Door")!), scene).Root.IsGroup);
    }

    [Fact]
    public void ComponentValues_AreGivenToAnother_Whole()
    {
        var scene = new Scene();
        var eye = scene.CreateGameObject("Eye").AddComponent<Camera>();
        var (from, to) = (scene.CreateGameObject("A").AddComponent<Bag>(), scene.CreateGameObject("B").AddComponent<Bag>());
        (from.Things, from.Eye, from.Secret) = (["key", "rope"], eye, 7);
        to.Things = ["stone", "stick", "straw"];
        Assert.Empty(SceneSerializer.PopulateComponent(to, SceneSerializer.SerializeComponent(from)));
        Assert.Equal(["key", "rope"], to.Things);
        Assert.Equal((eye, 7), (to.Eye, to.Secret));
        Assert.NotSame(from.Things, to.Things);

        var elsewhere = new Scene().CreateGameObject("C").AddComponent<Bag>();
        Assert.Single(SceneSerializer.PopulateComponent(elsewhere, SceneSerializer.SerializeComponent(from))); // no such eye there
        Assert.Null(elsewhere.Eye);
    }

    [Fact]
    public void Components_AreMovedAmongThemselves_AndSavedInThatOrder()
    {
        var scene = new Scene();
        var gameObject = scene.CreateGameObject("A");
        var (camera, bag, mover) = (gameObject.AddComponent<Camera>(), gameObject.AddComponent<Bag>(), gameObject.AddComponent<PlainMover>());
        Assert.True(gameObject.MoveComponent(mover, -1));
        Assert.True(gameObject.MoveComponent(mover, -9));
        Assert.False(gameObject.MoveComponent(mover, -1));
        Assert.Equal([gameObject.Transform, mover, camera, bag], gameObject.Components);
        var again = _serializer.Deserialize(_serializer.Serialize(scene)).Scene.Find("A")!;
        Assert.Equal([typeof(Transform), typeof(PlainMover), typeof(Camera), typeof(Bag)], again.Components.Select(c => c.GetType()));
        Assert.Throws<ArgumentException>(() => gameObject.MoveComponent(gameObject.Transform, 1));
    }
}
