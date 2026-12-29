// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.ECS;

namespace Borealise.Engine.Scenes.Tests;

/// <summary>What large scenes do in one go, and must not show from outside.</summary>
public sealed class ManyObjectsTests
{
    private sealed class Witness : Component
    {
        public List<string> Saw { get; } = [];

        public override void OnDestroy()
        {
            var scene = GameObject.Scene;
            Saw.Add($"{string.Join(",", scene.GameObjects.Select(o => o.Name))} {scene.Find("First")?.Name ?? "-"} {scene.RootObjects.Count} {scene.FindObjectsOfType<SpriteRenderer>().Count()}");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhoIsDestroyedInTheSameFrame_IsGoneForTheNext(bool running)
    {
        var scene = new Scene { RethrowScriptExceptions = true };
        var first = scene.CreateGameObject("First");
        first.AddComponent<SpriteRenderer>();
        var child = scene.CreateGameObject("Child", first.Transform);
        var second = scene.CreateGameObject("Second");
        var witness = second.AddComponent<Witness>();
        scene.CreateGameObject("Rest");
        if (running)
        {
            scene.Start();
        }

        first.Destroy();
        second.Destroy();
        if (running)
        {
            scene.Update(default);
        }

        Assert.Equal(running ? ["Second,Rest - 2 0"] : [], witness.Saw); // no callbacks in edit mode
        Assert.Equal(["Rest"], scene.GameObjects.Select(o => o.Name));
        Assert.True(child.IsDestroyed);
        Assert.Null(scene.FindById(child.Id));
        scene.Unload();
        Assert.Empty(scene.GameObjects);
        Assert.Empty(scene.RootObjects);
    }

    [Fact]
    public void APrefab_StillFindsWhatItNamesInTheScene()
    {
        var registry = TestRegistry.Create().Register<Inspector>();
        var serializer = new SceneSerializer(registry);
        var scene = new Scene();
        var (door, target) = (scene.CreateGameObject("Door"), new Scene().CreateGameObject("Lever"));
        var body = door.AddComponent<PlayerController>();
        var inspector = target.AddComponent<Inspector>();
        (inspector.Target, inspector.Controller) = (door, body);
        var copy = serializer.InstantiatePrefab(serializer.SerializePrefab(target), scene);
        Assert.Empty(copy.Diagnostics);
        var found = copy.Root.GetComponent<Inspector>()!;
        Assert.Equal((door, body), (found.Target, found.Controller));
    }

    [Fact]
    public void AskingForASystem_LeavesNoGarbage()
    {
        var scene = new Scene();
        scene.Start();
        _ = Wait.Seconds(scene.CreateGameObject("Waiter").AddComponent<Witness>(), 1f); // there is a system now
        _ = scene.Systems.Get<NoSuchSystem>();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            _ = scene.Systems.Get<NoSuchSystem>();
        }

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1000);
    }

    private sealed class NoSuchSystem : GameSystem;
}
